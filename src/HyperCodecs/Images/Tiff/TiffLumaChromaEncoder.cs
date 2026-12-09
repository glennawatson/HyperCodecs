// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;
using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes centered, interleaved luma-chroma to a forward-only classic TIFF destination.</summary>
internal static class TiffLumaChromaEncoder
{
    /// <summary>Appends the directory followed by the image strips.</summary>
    /// <param name="pixels">The exact top-down RGBA8 raster.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="destination">The byte writer receiving the TIFF.</param>
    /// <param name="subsampling">The chroma spacing.</param>
    /// <param name="compression">The selected non-JPEG compression.</param>
    /// <param name="cancellationToken">Cancels conversion and output.</param>
    internal static void Encode(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        TiffChromaSubsampling subsampling,
        TiffEncodingCompression compression,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, int.MaxValue / ImageSize.PixelBytes / size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.Width * size.Height * ImageSize.PixelBytes, nameof(pixels));
        var layout = Tiff8BitSegmentLayout.Create(size, subsampling, compression);
        if (layout.Compression == TiffCompression.Uncompressed)
        {
            EncodeRaw(pixels, layout, destination, cancellationToken);
            return;
        }

        EncodeCompressed(pixels, layout, destination, cancellationToken);
    }

    /// <summary>Converts directly into the output writer when all strip sizes are known upfront.</summary>
    /// <param name="pixels">The packed input raster.</param>
    /// <param name="layout">The uncompressed strip geometry.</param>
    /// <param name="destination">The forward-only output.</param>
    /// <param name="cancellationToken">Cancels conversion and output.</param>
    private static void EncodeRaw(
        ReadOnlySpan<byte> pixels,
        in Tiff8BitSegmentLayout layout,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        Tiff8BitSegmentDirectory.Write(layout, [], [], destination, cancellationToken);
        for (var index = 0; index < layout.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = layout.StripBytes(index);
            var consumed = Math.Min(pixels.Length, layout.FullInputBytes);
            var padded = length + (index + 1 < layout.Count ? length & 1 : 0);
            var strip = destination.GetSpan(padded)[..padded];
            TiffLumaChromaEncoderRows.Write(pixels[..consumed], layout, strip[..length], cancellationToken);
            strip[length..].Clear();
            destination.Advance(padded);
            pixels = pixels[consumed..];
        }
    }

    /// <summary>Stages only the encoded payload while reusing one decoded strip.</summary>
    /// <param name="pixels">The entire packed raster.</param>
    /// <param name="layout">The strip geometry and codec.</param>
    /// <param name="destination">The forward-only output.</param>
    /// <param name="cancellationToken">Cancels conversion, compression or copying.</param>
    private static void EncodeCompressed(
        ReadOnlySpan<byte> pixels,
        in Tiff8BitSegmentLayout layout,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        const int StackStripCount = TiffDeflateRaster.StackStripCount;
        int[]? lengthsRental = null;
        Span<int> lengths = layout.Count <= StackStripCount ? stackalloc int[StackStripCount] : (lengthsRental = ArrayPool<int>.Shared.Rent(layout.Count));
        var pooledPayload = default(TiffStripBuffer);
        try
        {
            using var adapter = TiffCompression.IsDeflate(layout.Compression) ? new TiffStripPayload() : null;
            using var zlib = adapter is null ? (ZlibMemberWriterSession?)null : ZlibMemberWriterSession.Open(adapter);
            ref var payload = ref (adapter is null ? ref pooledPayload : ref adapter.Buffer);
            lengths = lengths[..layout.Count];
            StageStrips(pixels, layout, lengths, ref payload, zlib, cancellationToken);
            Tiff8BitSegmentDirectory.Write(layout, lengths, [], destination, cancellationToken);
            payload.CopyTo(destination, cancellationToken);
        }
        finally
        {
            pooledPayload.Dispose();
            if (lengthsRental is not null)
            {
                ArrayPool<int>.Shared.Return(lengthsRental);
            }
        }
    }

    /// <summary>Converts each strip once and appends one independently coded payload.</summary>
    /// <param name="pixels">The packed input raster.</param>
    /// <param name="layout">The strip geometry and codec.</param>
    /// <param name="lengths">The byte counts to fill.</param>
    /// <param name="payload">The encoded staging storage.</param>
    /// <param name="zlib">The reused compressor when writing Deflate.</param>
    /// <param name="cancellationToken">Cancels converting or compressing a strip.</param>
    private static void StageStrips(
        ReadOnlySpan<byte> pixels,
        in Tiff8BitSegmentLayout layout,
        Span<int> lengths,
        ref TiffStripBuffer payload,
        ZlibMemberWriterSession? zlib,
        CancellationToken cancellationToken)
    {
        var maximum = Tiff8BitSegmentDirectory.MaximumPayload(layout);
        ZstandardEncoderWorkspace workspace = default;
        var rented = ArrayPool<byte>.Shared.Rent(layout.FullStripBytes);
        try
        {
            for (var index = 0; index < lengths.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                payload.Pad((int)(payload.Length & 1));
                var start = payload.Length;
                var strip = rented.AsSpan(0, layout.StripBytes(index));
                var consumed = Math.Min(pixels.Length, layout.FullInputBytes);
                TiffLumaChromaEncoderRows.Write(pixels[..consumed], layout, strip, cancellationToken);
                if (layout.Compression == TiffCompression.Zstandard)
                {
                    _ = TiffZstandardRaster.WriteStrip(strip, ref payload, ref workspace, cancellationToken);
                }
                else
                {
                    WriteCompressedStrip(strip, ref payload, zlib, cancellationToken);
                }

                ArgumentOutOfRangeException.ThrowIfGreaterThan(payload.Length, maximum, nameof(pixels));
                lengths[index] = (int)(payload.Length - start);
                pixels = pixels[consumed..];
            }
        }
        finally
        {
            workspace.Release();
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Encodes one independent strip using zlib or the Section 13 LZW stream.</summary>
    /// <param name="samples">The strip's packed sampling units.</param>
    /// <param name="payload">The output for all encoded strips.</param>
    /// <param name="zlib">The shared Deflate session, when selected.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    private static void WriteCompressedStrip(
        ReadOnlySpan<byte> samples,
        ref TiffStripBuffer payload,
        ZlibMemberWriterSession? zlib,
        CancellationToken cancellationToken)
    {
        if (zlib is { } encoder)
        {
            encoder.Begin();
            encoder.Write(samples, true, cancellationToken);
            return;
        }

        // Every input byte emits at most one 12-bit data code; clear codes are farther apart than two samples.
        const int ControlBytes = 8;
        var capacity = samples.Length <= TiffDeflateRaster.TargetStripBytes
            ? samples.Length + samples.Length + ControlBytes
            : TiffLzwEncoder.EncodeRaw(samples, [], cancellationToken);
        var output = payload.GetSpan(capacity);
        payload.Advance(TiffLzwEncoder.EncodeRaw(samples, output, cancellationToken));
    }
}
