// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.ProRes;

/// <summary>Stages a progressive picture so required lengths precede the compressed bytes.</summary>
internal static class ProResPictureWriter
{
    /// <summary>The largest size to request from the caller in one write.</summary>
    private const int CopyBytes = 32_768;

    /// <summary>Caps the initial estimate when encoding large, highly compressible frames.</summary>
    private const int MaximumInitialEstimate = 1_048_576;

    /// <summary>Writes the frame header, picture header, slice table, and slices.</summary>
    /// <param name="image">The validated planar source frame.</param>
    /// <param name="options">The frame dimensions and quantization index.</param>
    /// <param name="destination">The encoded frame destination.</param>
    /// <param name="cancellationToken">Cancels work between slices and output blocks.</param>
    internal static void Write(
        ProResPlanes image,
        ProResEncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var layout = ProResPictureLayout.Create(options);
        var prefixBytes = ProResFrameHeaders.SliceTableOffset + (layout.SliceCount * sizeof(ushort));
        var estimate = (int)Math.Min(((long)options.Width * options.Height) >> 1, MaximumInitialEstimate);
        var rented = ArrayPool<byte>.Shared.Rent(prefixBytes + estimate + ProResSliceWriter.MaximumSliceBytes);
        try
        {
            var length = EncodeSlices(image, layout, options.QuantizationIndex, prefixBytes, ref rented, cancellationToken);
            var frame = rented.AsSpan(0, length);
            ProResFrameHeaders.Write(frame, options, layout.SliceCount);
            Publish(frame, destination, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Leaves room for the complete worst-case following slice without a second encoding pass.</summary>
    /// <param name="used">The bytes already reserved or written.</param>
    /// <param name="buffer">The staging rental that is grown on demand.</param>
    /// <exception cref="ArgumentOutOfRangeException">The complete frame does not fit in a managed staging buffer.</exception>
    internal static void ReserveSlice(int used, ref byte[] buffer)
    {
        if (buffer.Length - used >= ProResSliceWriter.MaximumSliceBytes)
        {
            return;
        }

        var required = (long)used + ProResSliceWriter.MaximumSliceBytes;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(required, (long)Array.MaxLength);
        var nextLength = Math.Max(required, Math.Min((long)buffer.Length + (buffer.Length >> 1), Array.MaxLength));
        var replacement = ArrayPool<byte>.Shared.Rent((int)nextLength);
        buffer.AsSpan(0, used).CopyTo(replacement);
        ArrayPool<byte>.Shared.Return(buffer);
        buffer = replacement;
    }

    /// <summary>Writes slices in raster order and records their coded sizes, per SMPTE RDD 36 §5.2.</summary>
    /// <param name="image">The planar source frame.</param>
    /// <param name="layout">The macroblock and slice geometry.</param>
    /// <param name="quantizationIndex">The slice quantization index.</param>
    /// <param name="offset">The first slice position, after the header and table.</param>
    /// <param name="buffer">The staging buffer, replaced when a larger rental is needed.</param>
    /// <param name="cancellationToken">Cancels work between slices.</param>
    /// <returns>The length of the populated frame.</returns>
    private static int EncodeSlices(
        ProResPlanes image,
        ProResPictureLayout layout,
        int quantizationIndex,
        int offset,
        ref byte[] buffer,
        CancellationToken cancellationToken)
    {
        var tableOffset = ProResFrameHeaders.SliceTableOffset;
        for (var row = 0; row < layout.MacroblockHeight; row++)
        {
            for (var column = 0; column < layout.MacroblockWidth;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReserveSlice(offset, ref buffer);
                var slice = new ProResSlice(column, row, layout.SliceWidth(column));
                var length = ProResSliceWriter.Write(image, slice, quantizationIndex, buffer.AsSpan(offset));
                BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(tableOffset), (ushort)length);
                offset += length;
                tableOffset += sizeof(ushort);
                column += slice.Macroblocks;
            }
        }

        return offset;
    }

    /// <summary>Copies the staged frame without requiring one large contiguous destination segment.</summary>
    /// <param name="frame">The final coded frame.</param>
    /// <param name="destination">The caller's destination.</param>
    /// <param name="cancellationToken">Cancels work between output blocks.</param>
    private static void Publish(ReadOnlySpan<byte> frame, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!frame.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(CopyBytes, frame.Length);
            frame[..length].CopyTo(destination.GetSpan(length));
            destination.Advance(length);
            frame = frame[length..];
        }
    }
}
