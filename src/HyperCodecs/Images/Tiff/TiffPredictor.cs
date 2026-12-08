// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Undoes TIFF 6.0 section 14 horizontal differencing within each sample channel.</summary>
internal static class TiffPredictor
{
    /// <summary>Restores a segment's rows in file byte order.</summary>
    /// <param name="data">The segment after decompression and before color conversion.</param>
    /// <param name="rowBytes">The number of bytes per encoded row.</param>
    /// <param name="format">The storage format of the samples.</param>
    /// <param name="cancellationToken">Cancels row restoration.</param>
    internal static void Reverse(Span<byte> data, int rowBytes, TiffSampleLayout format, CancellationToken cancellationToken)
    {
        if (format.Bits == TiffSampleLayout.ByteBits)
        {
            ReverseByteRows(data, rowBytes, format.SegmentSamples, cancellationToken);
            return;
        }

        while (!data.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = data[..rowBytes];
            switch (format.Bits)
            {
                case TiffSampleLayout.ShortBits:
                {
                    ReverseShorts(MemoryMarshal.Cast<byte, ushort>(row), format.SegmentSamples, format.LittleEndian);
                    break;
                }

                default:
                {
                    ReverseLongs(MemoryMarshal.Cast<byte, uint>(row), format.SegmentSamples, format.LittleEndian);
                    break;
                }
            }

            data = data[rowBytes..];
        }
    }

    /// <summary>Restores each independent row of byte-aligned eight-bit differences.</summary>
    /// <param name="data">The differenced rows.</param>
    /// <param name="rowBytes">The stored row stride.</param>
    /// <param name="channels">The number of samples per pixel within this segment.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void ReverseByteRows(Span<byte> data, int rowBytes, int channels, CancellationToken cancellationToken)
    {
        while (!data.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReverseBytes(data[..rowBytes], channels);
            data = data[rowBytes..];
        }
    }

    /// <summary>Adds each byte difference to the previous byte in that channel.</summary>
    /// <param name="row">One prediction row.</param>
    /// <param name="stride">Samples between consecutive pixels in the same channel.</param>
    internal static void ReverseBytes(Span<byte> row, int stride)
    {
        var start = stride is TiffRedGreenBlue8.Components or ImageSize.PixelBytes && row.Length - stride >= Vector128<byte>.Count && Vector128.IsHardwareAccelerated
            ? TiffColorBytePrediction.Reverse(row, stride)
            : stride;
        for (var index = start; index < row.Length; index++)
        {
            row[index] = unchecked((byte)(row[index] + row[index - stride]));
        }
    }

    /// <summary>Adds each 16-bit difference to the previous sample in that channel.</summary>
    /// <param name="row">One prediction row.</param>
    /// <param name="stride">Samples between consecutive pixels in the same channel.</param>
    /// <param name="littleEndian">Whether samples use little endian byte order.</param>
    internal static void ReverseShorts(Span<ushort> row, int stride, bool littleEndian)
    {
        var swap = littleEndian != BitConverter.IsLittleEndian;
        var start = stride == TiffRedGreenBlueWordPrediction.Channels && Vector128.IsHardwareAccelerated
            ? TiffRedGreenBlueWordPrediction.Reverse(row, swap)
            : stride;
        for (var index = start; index < row.Length; index++)
        {
            var previous = row[index - stride];
            var difference = row[index];
            row[index] = swap
                ? BinaryPrimitives.ReverseEndianness(unchecked((ushort)(BinaryPrimitives.ReverseEndianness(previous) + BinaryPrimitives.ReverseEndianness(difference))))
                : unchecked((ushort)(previous + difference));
        }
    }

    /// <summary>Adds each 32-bit difference to the previous sample in that channel.</summary>
    /// <param name="row">One prediction row.</param>
    /// <param name="stride">Samples between consecutive pixels in the same channel.</param>
    /// <param name="littleEndian">Whether samples use little endian byte order.</param>
    private static void ReverseLongs(Span<uint> row, int stride, bool littleEndian)
    {
        var swap = littleEndian != BitConverter.IsLittleEndian;
        for (var index = stride; index < row.Length; index++)
        {
            var previous = row[index - stride];
            var difference = row[index];
            row[index] = swap
                ? BinaryPrimitives.ReverseEndianness(unchecked(BinaryPrimitives.ReverseEndianness(previous) + BinaryPrimitives.ReverseEndianness(difference)))
                : unchecked(previous + difference);
        }
    }
}
