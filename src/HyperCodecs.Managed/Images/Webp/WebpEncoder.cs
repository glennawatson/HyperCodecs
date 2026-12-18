// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Webp;

/// <summary>Writes lossless still WebP files from packed, straight RGBA pixels.</summary>
internal static class WebpEncoder
{
    /// <summary>The largest representable lossless image dimension.</summary>
    internal const int MaximumDimension = 1 << DimensionBits;

    /// <summary>The bits used for each dimension, less one, in the VP8L image header.</summary>
    private const int DimensionBits = 14;

    /// <summary>The alpha hint bit above both dimensions.</summary>
    private const uint AlphaHint = 1U << (DimensionBits + DimensionBits);

    /// <summary>The stack limit for temporary raster words.</summary>
    private const int StackPixels = 256;

    /// <summary>The smallest nonuniform raster for which the predictor is used.</summary>
    private const int PredictionMinimum = 16;

    /// <summary>The VP8L marker byte before the packed image dimensions.</summary>
    private const byte LosslessSignature = 0x2F;

    /// <summary>The fixed VP8L signature and size fields.</summary>
    private const int LosslessHeader = 1 + sizeof(uint);

    /// <summary>The RIFF chunk prefix and size.</summary>
    private const int RiffPrefix = sizeof(uint) + sizeof(uint);

    /// <summary>The RIFF form type plus the VP8L chunk header.</summary>
    private const int ImageChunkPrefix = sizeof(uint) + sizeof(uint) + sizeof(uint);

    /// <summary>The number of bytes written before the VP8L chunk in a still file.</summary>
    private const int StillPrefix = RiffPrefix + sizeof(uint);

    /// <summary>The bit width of a transform identifier.</summary>
    private const int TransformTypeBits = 2;

    /// <summary>The width of the predictor block exponent field.</summary>
    private const int BlockSizeBits = 3;

    /// <summary>The stored exponent selecting a 512-pixel predictor block.</summary>
    private const uint PredictorBlockExponent = 7;

    /// <summary>The RGBA word selecting the left predictor in every block.</summary>
    private const uint LeftPredictor = 0xFF000100U;

    /// <summary>The shift for converting bit counts to byte counts.</summary>
    private const int ByteShift = 3;

    /// <summary>The rounding bias when computing encoded bytes from a bit count.</summary>
    private const int ByteRound = (1 << ByteShift) - 1;

    /// <summary>Appends one lossless still WebP file as specified by RFC 9649 §§2.6 and 3.</summary>
    /// <param name="pixels">The complete top-down, straight RGBA8 raster.</param>
    /// <param name="size">The dimensions, from 1 to 16,384 pixels on each axis.</param>
    /// <param name="destination">The output writer, which may receive a partial file on cancellation.</param>
    /// <param name="cancellationToken">Cancels before output or during raster encoding.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions or the input byte count are invalid.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, MaximumDimension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, MaximumDimension);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        _ = EncodeImage(pixels, size, default, new(destination), cancellationToken);
    }

    /// <summary>Encodes a validated rectangle and writes its still or animation framing.</summary>
    /// <param name="pixels">The packed, straight RGBA8 rectangle.</param>
    /// <param name="size">The rectangle dimensions.</param>
    /// <param name="frame">The framing to write around the VP8L image.</param>
    /// <param name="destination">The output window.</param>
    /// <param name="cancellationToken">Cancels raster processing.</param>
    /// <returns>Whether the image contains nonopaque samples.</returns>
    internal static bool EncodeImage(ReadOnlySpan<byte> pixels, ImageSize size, WebpImageOutput frame, scoped WebpEncodeOutput destination, CancellationToken cancellationToken)
    {
        var image = WebpEncodePixels.Analyze(pixels, cancellationToken);
        if (image.Uniform)
        {
            WriteConstant(size, image, frame, destination, cancellationToken);
        }
        else
        {
            PrepareRaster(pixels, size, image.HasAlpha, frame, destination, cancellationToken);
        }

        return image.HasAlpha;
    }

    /// <summary>Writes a single-symbol model without allocating or emitting per-pixel symbols.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="image">The constant color and alpha hint.</param>
    /// <param name="frame">The framing to write around the VP8L image.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels before any output is written.</param>
    private static void WriteConstant(ImageSize size, WebpEncodePixelInformation image, WebpImageOutput frame, scoped WebpEncodeOutput destination, CancellationToken cancellationToken)
    {
        scoped var counter = new WebpEncodeBits(default);
        WritePrefix(ref counter, predict: false);
        WebpEncodeRaster.DescribeConstant(ref counter, image.First);
        var payload = PayloadBytes(counter.MeasuredBits);
        cancellationToken.ThrowIfCancellationRequested();

        WriteHeader(size, image.HasAlpha, payload, frame, destination);
        scoped var bits = new WebpEncodeBits(destination);
        WritePrefix(ref bits, predict: false);
        WebpEncodeRaster.DescribeConstant(ref bits, image.First);
        bits.Finish();
        WritePad(payload, destination);
    }

    /// <summary>Prepares a raster suitable for fast scanning and repeat matching.</summary>
    /// <param name="pixels">The original RGBA bytes.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="hasAlpha">Whether any original pixel is translucent.</param>
    /// <param name="frame">The framing to write around the VP8L image.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels while preparing or encoding the raster.</param>
    private static void PrepareRaster(ReadOnlySpan<byte> pixels, ImageSize size, bool hasAlpha, WebpImageOutput frame, scoped WebpEncodeOutput destination, CancellationToken cancellationToken)
    {
        var count = size.Width * size.Height;
        var predict = count >= PredictionMinimum;
        uint[]? rented = null;
        Span<uint> raster = count <= StackPixels
            ? stackalloc uint[count]
            : (rented = ArrayPool<uint>.Shared.Rent(count)).AsSpan(0, count);
        try
        {
            WebpEncodePixels.Prepare(pixels, size, raster, predict, cancellationToken);
            WriteRaster(raster, size, hasAlpha, predict, frame, destination, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<uint>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Counts the exact RIFF payload before writing it, without retaining compressed image bytes.</summary>
    /// <param name="pixels">The literal or predicted RGBA words.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="hasAlpha">Whether the original raster has any translucency.</param>
    /// <param name="predict">Whether to signal the left predictor.</param>
    /// <param name="frame">The framing to write around the VP8L image.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels either raster pass.</param>
    private static void WriteRaster(
        scoped ReadOnlySpan<uint> pixels,
        ImageSize size,
        bool hasAlpha,
        bool predict,
        WebpImageOutput frame,
        scoped WebpEncodeOutput destination,
        CancellationToken cancellationToken)
    {
        Span<int> frequencies = stackalloc int[WebpEncodeRaster.Symbols];
        Span<byte> lengths = stackalloc byte[WebpEncodeRaster.Symbols];
        Span<WebpEncodeCode> codes = stackalloc WebpEncodeCode[WebpEncodeRaster.Symbols];
        var extraBits = WebpEncodeRaster.Count(pixels, size.Width, frequencies, cancellationToken);
        var rasterBits = WebpEncodeRaster.Build(frequencies, lengths, codes);
        scoped var counter = new WebpEncodeBits(default);
        WritePrefix(ref counter, predict);
        WebpEncodeRaster.Describe(ref counter, lengths);
        var payload = PayloadBytes(counter.MeasuredBits + rasterBits + extraBits);
        cancellationToken.ThrowIfCancellationRequested();

        WriteHeader(size, hasAlpha, payload, frame, destination);
        scoped var bits = new WebpEncodeBits(destination);
        WritePrefix(ref bits, predict);
        WebpEncodeRaster.Describe(ref bits, lengths);
        WebpEncodeRaster.Write(ref bits, pixels, size.Width, codes, cancellationToken);
        bits.Finish();
        WritePad(payload, destination);
    }

    /// <summary>Signals the optional constant predictor map and the single main prefix group.</summary>
    /// <param name="bits">The writer or measuring counter.</param>
    /// <param name="predict">Whether the raster was transformed with the left predictor.</param>
    private static void WritePrefix(scoped ref WebpEncodeBits bits, bool predict)
    {
        if (predict)
        {
            bits.Write(1, 1);
            bits.Write(0, TransformTypeBits);
            bits.Write(PredictorBlockExponent, BlockSizeBits);
            bits.Write(0, 1); // No color cache in the auxiliary predictor map.
            WebpEncodeRaster.DescribeConstant(ref bits, LeftPredictor);
        }

        bits.Write(0, 1); // End of transforms.
        bits.Write(0, 1); // No color cache.
        bits.Write(0, 1); // One prefix group for the whole image.
    }

    /// <summary>Writes the RIFF form, padded chunk size and fixed VP8L fields.</summary>
    /// <param name="size">The original dimensions.</param>
    /// <param name="hasAlpha">The alpha-use hint.</param>
    /// <param name="payload">The unpadded VP8L chunk length.</param>
    /// <param name="frame">The framing to write around the VP8L image.</param>
    /// <param name="destination">The output writer.</param>
    private static void WriteHeader(ImageSize size, bool hasAlpha, uint payload, WebpImageOutput frame, scoped WebpEncodeOutput destination)
    {
        var prefix = frame.Animated ? WebpAnimationEncoding.FramePrefix : StillPrefix;
        var length = prefix + WebpChunk.HeaderBytes + LosslessHeader;
        var header = destination.GetSpan(length);
        if (frame.Animated)
        {
            WebpAnimationEncoding.WriteFrameHeader(header, size, frame, payload);
        }
        else
        {
            "RIFF"u8.CopyTo(header);
            BinaryPrimitives.WriteUInt32LittleEndian(header[sizeof(uint)..], (uint)ImageChunkPrefix + payload + (payload & 1U));
            "WEBP"u8.CopyTo(header[RiffPrefix..]);
        }

        var chunk = header[prefix..];
        "VP8L"u8.CopyTo(chunk);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk[sizeof(uint)..], payload);
        chunk[WebpChunk.HeaderBytes] = LosslessSignature;
        var dimensions = (uint)((size.Width - 1) | ((size.Height - 1) << DimensionBits));
        BinaryPrimitives.WriteUInt32LittleEndian(chunk[(WebpChunk.HeaderBytes + 1)..], dimensions | (hasAlpha ? AlphaHint : 0));
        destination.Advance(length);
    }

    /// <summary>Calculates a chunk length from its fixed fields and byte-rounded raster stream.</summary>
    /// <param name="bits">The number of transform and raster bits.</param>
    /// <returns>The unpadded VP8L chunk length.</returns>
    private static uint PayloadBytes(long bits) => (uint)LosslessHeader + (uint)((bits + ByteRound) >> ByteShift);

    /// <summary>Aligns an odd-length chunk with one zero byte outside its declared payload.</summary>
    /// <param name="payload">The unpadded chunk length.</param>
    /// <param name="destination">The output writer.</param>
    private static void WritePad(uint payload, scoped WebpEncodeOutput destination)
    {
        if ((payload & 1) == 0)
        {
            return;
        }

        destination.GetSpan(1)[0] = 0;
        destination.Advance(1);
    }
}
