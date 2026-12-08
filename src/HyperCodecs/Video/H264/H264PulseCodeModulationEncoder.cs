// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.H264;

/// <summary>Writes a standalone H.264 Annex B stream containing one picture without compressing its samples.</summary>
public static class H264PulseCodeModulationEncoder
{
    /// <summary>The I_PCM macroblock type in H.264 Table 7-11.</summary>
    private const int PulseCodeModulationType = 25;

    /// <summary>The byte count of an aligned, padded I_PCM macroblock header.</summary>
    private const int PulseCodeModulationHeaderBytes = sizeof(ushort);

    /// <summary>The first byte of the Exp-Golomb code for 25, with the last code bit and padding zero.</summary>
    private const byte PulseCodeModulationHeaderFirstByte = 0x0D;

    /// <summary>The divisor for the High 10 coded slice limit in H.264 Annex A.3.3 (k).</summary>
    private const int SliceBudgetDivisor = 4;

    /// <summary>The maximum number of macroblocks written per slice.</summary>
    private const int MaxSliceMacroblocks = H264PulseCodeModulationGeometry.MaxMacroblocks / SliceBudgetDivisor;

    /// <summary>Appends one progressive 8-bit YUV 4:2:0 IDR picture and its parameter sets.</summary>
    /// <param name="picture">The picture to copy without changing sample values. Its timestamp is not stored.</param>
    /// <param name="destination">Receives a standalone Annex B High 10 stream at Level 1 or 5.1.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may already contain partial output.</param>
    /// <exception cref="ArgumentNullException">The picture or destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions are odd, empty or above Level 5.1 limits.</exception>
    public static void Encode(VideoFrame picture, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Encode(picture.Y, picture.U, picture.V, picture.Width, picture.Height, destination, cancellationToken);
    }

    /// <summary>Appends one progressive 8-bit YUV 4:2:0 IDR picture and its parameter sets.</summary>
    /// <param name="luma">The tightly packed luma plane in top-down raster order.</param>
    /// <param name="blue">The tightly packed Cb plane in top-down raster order, at half width and height.</param>
    /// <param name="red">The tightly packed Cr plane in top-down raster order, at half width and height.</param>
    /// <param name="width">The positive even width of the luma plane.</param>
    /// <param name="height">The positive even height of the luma plane.</param>
    /// <param name="destination">Receives a standalone Annex B High 10 stream at Level 1 or 5.1.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may already contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions exceed the supported range or the plane lengths do not match the dimensions.</exception>
    public static void Encode(
        ReadOnlySpan<byte> luma,
        ReadOnlySpan<byte> blue,
        ReadOnlySpan<byte> red,
        int width,
        int height,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var size = H264PulseCodeModulationGeometry.Validate(width, height);
        var chromaSamples = (width / H264PulseCodeModulationGeometry.CropUnit) * (height / H264PulseCodeModulationGeometry.CropUnit);
        ArgumentOutOfRangeException.ThrowIfNotEqual(luma.Length, width * height, nameof(luma));
        ArgumentOutOfRangeException.ThrowIfNotEqual(blue.Length, chromaSamples, nameof(blue));
        ArgumentOutOfRangeException.ThrowIfNotEqual(red.Length, chromaSamples, nameof(red));
        cancellationToken.ThrowIfCancellationRequested();

        var bits = new H264AnnexBWriter(destination);
        H264PulseCodeModulationHeaders.WriteSequence(ref bits, size);
        H264PulseCodeModulationHeaders.WritePicture(ref bits);
        WriteSlices(ref bits, luma, blue, red, size, cancellationToken);
    }

    /// <summary>Writes successive noninterleaved slices in macroblock raster order.</summary>
    /// <param name="bits">The Annex B writer.</param>
    /// <param name="luma">The visible luma plane.</param>
    /// <param name="blue">The visible Cb plane.</param>
    /// <param name="red">The visible Cr plane.</param>
    /// <param name="size">The validated picture dimensions.</param>
    /// <param name="cancellationToken">Cancels at macroblock boundaries.</param>
    private static void WriteSlices(
        scoped ref H264AnnexBWriter bits,
        ReadOnlySpan<byte> luma,
        ReadOnlySpan<byte> blue,
        ReadOnlySpan<byte> red,
        H264PulseCodeModulationGeometry size,
        CancellationToken cancellationToken)
    {
        var macroblocks = size.Columns * size.Rows;
        for (var first = 0; first < macroblocks; first += MaxSliceMacroblocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            H264PulseCodeModulationHeaders.WriteSlice(ref bits, first);
            var range = new Range(first, Math.Min(first + MaxSliceMacroblocks, macroblocks));
            WriteSamples(ref bits, luma, blue, red, size, range, cancellationToken);
            bits.FinishRawByteSequencePayload();
        }
    }

    /// <summary>Writes one slice's I_PCM macroblocks (H.264 §7.3.5).</summary>
    /// <param name="bits">The Annex B writer.</param>
    /// <param name="luma">The visible luma plane.</param>
    /// <param name="blue">The visible Cb plane.</param>
    /// <param name="red">The visible Cr plane.</param>
    /// <param name="size">The validated picture dimensions.</param>
    /// <param name="range">The start and exclusive end macroblock indices of this slice.</param>
    /// <param name="cancellationToken">Cancels at macroblock boundaries.</param>
    private static void WriteSamples(
        scoped ref H264AnnexBWriter bits,
        ReadOnlySpan<byte> luma,
        ReadOnlySpan<byte> blue,
        ReadOnlySpan<byte> red,
        H264PulseCodeModulationGeometry size,
        Range range,
        CancellationToken cancellationToken)
    {
        // Only the first macroblock can begin partway through a byte, immediately after the slice header.
        bits.WriteUnsigned(PulseCodeModulationType);
        bits.Align();
        Span<byte> block = stackalloc byte[PulseCodeModulationHeaderBytes + H264PulseCodeModulationBlock.Size];
        block[0] = PulseCodeModulationHeaderFirstByte;
        block[1] = 0;
        var columns = size.Columns;
        var first = range.Start.Value;
        var end = range.End.Value;
        var row = Math.DivRem(first, columns, out var column);
        for (var index = first; index < end; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            H264PulseCodeModulationBlock.Gather(luma, blue, red, size, column, row, block[PulseCodeModulationHeaderBytes..]);
            bits.WriteBytes(block[(index == first ? PulseCodeModulationHeaderBytes : 0)..]);
            column++;
            if (column != columns)
            {
                continue;
            }

            column = 0;
            row++;
        }
    }
}
