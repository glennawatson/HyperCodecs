// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes non-differential, predictive Huffman lossless JPEG (T.81 Annex H).</summary>
internal static class JpegLosslessEncoder
{
    /// <summary>The sample depth of packed RGBA8 input.</summary>
    private const int BytePrecision = 8;

    /// <summary>The scratch buffer that batches the bytes written to the destination.</summary>
    private const int EntropyBufferBytes = 512;

    /// <summary>Appends a SOF3 frame preserving RGB exactly and discarding the input alpha channel.</summary>
    /// <param name="pixels">The exact packed, top-down RGBA8 pixels without row padding.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="destination">The writer to which the encoded frame is appended.</param>
    /// <param name="cancellationToken">Cancels before the header or between rows; partial output may remain.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions or pixel length are invalid for JPEG.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var encoding = new JpegLosslessEncoding(size, BytePrecision, JpegLosslessEncoding.RedGreenBlueComponents);
        encoding.Validate();
        var stride = size.Width * ImageSize.PixelBytes;
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)pixels.Length, (long)stride * size.Height, nameof(pixels));

        JpegLosslessEncoderMarkers.Write(destination, encoding);
        Span<byte> scratch = stackalloc byte[EntropyBufferBytes];
        var writer = new JpegEntropyWriter<IBufferWriter<byte>>(destination, scratch);
        var above = ReadOnlySpan<byte>.Empty;
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.Slice(y * stride, stride);
            JpegLosslessEncoderRows.WriteRedGreenBlue(ref writer, row, above, encoding.Initial);
            above = row;
        }

        writer.Finish();
        JpegEncoderMarkers.WriteEnd(destination);
    }

    /// <summary>Appends a SOF3 frame of unsigned interleaved samples without changing the sample values.</summary>
    /// <param name="samples">The exact component samples in pixel and frame-component order.</param>
    /// <param name="encoding">The dimensions, 2–16 bit precision and one to four full-resolution components.</param>
    /// <param name="destination">The writer to which the encoded frame is appended.</param>
    /// <param name="cancellationToken">Cancels validation and encoding between rows; partial output may remain.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The layout is invalid or a sample exceeds its declared precision.</exception>
    internal static void EncodeRaw(
        ReadOnlySpan<ushort> samples,
        JpegLosslessEncoding encoding,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        encoding.Validate();
        var stride = encoding.Size.Width * encoding.Components;
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)samples.Length, (long)stride * encoding.Size.Height, nameof(samples));
        ValidateSamples(samples, encoding.Precision, stride, cancellationToken);

        JpegLosslessEncoderMarkers.Write(destination, encoding);
        Span<byte> scratch = stackalloc byte[EntropyBufferBytes];
        var writer = new JpegEntropyWriter<IBufferWriter<byte>>(destination, scratch);
        var above = ReadOnlySpan<ushort>.Empty;
        for (var y = 0; y < encoding.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = samples.Slice(y * stride, stride);
            JpegLosslessEncoderRows.WriteRaw(ref writer, row, above, encoding.Initial, encoding.Components);
            above = row;
        }

        writer.Finish();
        JpegEncoderMarkers.WriteEnd(destination);
    }

    /// <summary>Checks that no raw component sample exceeds the declared precision before writing any marker.</summary>
    /// <param name="samples">The raw input samples.</param>
    /// <param name="precision">The frame's validated sample precision.</param>
    /// <param name="stride">The number of samples in one row.</param>
    /// <param name="cancellationToken">Cancels validation between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">A sample exceeds the range allowed by the frame's precision.</exception>
    private static void ValidateSamples(ReadOnlySpan<ushort> samples, int precision, int stride, CancellationToken cancellationToken)
    {
        if (precision == JpegLosslessEncoding.MaximumPrecision)
        {
            return;
        }

        var maximum = (ushort)((1 << precision) - 1);
        for (var offset = 0; offset < samples.Length; offset += stride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var outOfRange = samples.Slice(offset, stride).ContainsAnyExceptInRange((ushort)0, maximum);
            ArgumentOutOfRangeException.ThrowIfEqual(outOfRange, true, nameof(samples));
        }
    }
}
