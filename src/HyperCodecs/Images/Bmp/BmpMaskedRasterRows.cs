// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes colour bytes from BMP RGB555 or the stored BITFIELDS masks.</summary>
internal static class BmpMaskedRasterRows
{
    /// <summary>The output red byte in a BGRA row.</summary>
    private const int Red = ImageSize.PixelBytes - 2;

    /// <summary>The output opacity byte in a BGRA row.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Moves the channel shuffle to the corresponding pixel of the input vector.</summary>
    private static readonly Vector128<byte> PixelOffsets =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0x00, 0x04, 0x04, 0x04, 0x04, 0x08, 0x08, 0x08, 0x08, 0x0C, 0x0C, 0x0C, 0x0C);

    /// <summary>Extracts opaque RGB from a 16- or 32-bit stored word.</summary>
    /// <param name="source">The source row including padding.</param>
    /// <param name="output">The RGB24 row.</param>
    /// <param name="masks">The checked colour masks.</param>
    /// <param name="depth">The number of encoded bits per pixel.</param>
    internal static void WriteRedGreenBlue(ReadOnlySpan<byte> source, Span<byte> output, in BmpMasks masks, int depth)
    {
        var stride = depth / BmpHeader.IndexDepth;
        while (!output.IsEmpty)
        {
            var sample = ReadSample(source, stride);
            output[0] = masks.Red.ExtractTruncated(sample);
            output[1] = masks.Green.ExtractTruncated(sample);
            output[Red] = masks.Blue.ExtractTruncated(sample);
            source = source[stride..];
            output = output[PackedRedGreenBlueSamples.PixelBytes..];
        }
    }

    /// <summary>Extracts BGRA while preserving the encoded straight opacity channel.</summary>
    /// <param name="source">The source row including padding.</param>
    /// <param name="output">The BGRA32 row.</param>
    /// <param name="masks">The checked colour and alpha masks.</param>
    /// <param name="depth">The number of encoded bits per pixel.</param>
    internal static void WriteBlueGreenRedAlpha(ReadOnlySpan<byte> source, Span<byte> output, in BmpMasks masks, int depth)
    {
        if (masks is { Blue.Maximum: byte.MaxValue, Green.Maximum: byte.MaxValue, Red.Maximum: byte.MaxValue, Alpha.Maximum: byte.MaxValue })
        {
            WriteByteChannels(source, output, in masks);
            return;
        }

        var stride = depth / BmpHeader.IndexDepth;
        while (!output.IsEmpty)
        {
            var sample = ReadSample(source, stride);
            output[0] = masks.Blue.ExtractTruncated(sample);
            output[1] = masks.Green.ExtractTruncated(sample);
            output[Red] = masks.Red.ExtractTruncated(sample);
            output[Alpha] = masks.Alpha.ExtractTruncated(sample);
            source = source[stride..];
            output = output[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Reorders byte-aligned channels without unpacking a sample word.</summary>
    /// <param name="source">The stored four-byte pixels.</param>
    /// <param name="output">The straight BGRA row.</param>
    /// <param name="masks">The four non-overlapping byte masks.</param>
    private static void WriteByteChannels(ReadOnlySpan<byte> source, Span<byte> output, in BmpMasks masks)
    {
        var blue = (byte)(masks.Blue.Shift / BmpHeader.IndexDepth);
        var green = (byte)(masks.Green.Shift / BmpHeader.IndexDepth);
        var red = (byte)(masks.Red.Shift / BmpHeader.IndexDepth);
        var alpha = (byte)(masks.Alpha.Shift / BmpHeader.IndexDepth);
        if (blue == 0 && green == 1 && red == Red && alpha == Alpha)
        {
            source[..output.Length].CopyTo(output);
            return;
        }

        if (BmpBlueGreenRedRows.IsShuffleAccelerated)
        {
            var indices = Vector128.Create(blue, green, red, alpha, blue, green, red, alpha, blue, green, red, alpha, blue, green, red, alpha) + PixelOffsets;
            var width = Vector128<byte>.Count;
            while (output.Length >= width)
            {
                var value = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                Vector128.Shuffle(value, indices).StoreUnsafe(ref MemoryMarshal.GetReference(output));
                source = source[width..];
                output = output[width..];
            }
        }

        while (!output.IsEmpty)
        {
            output[0] = source[blue];
            output[1] = source[green];
            output[Red] = source[red];
            output[Alpha] = source[alpha];
            source = source[ImageSize.PixelBytes..];
            output = output[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Reads a stored little-endian packed colour word.</summary>
    /// <param name="source">The bytes beginning at a pixel.</param>
    /// <param name="stride">The number of bytes per pixel.</param>
    /// <returns>The bytes as an unsigned sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadSample(ReadOnlySpan<byte> source, int stride) => stride == sizeof(ushort)
        ? BinaryPrimitives.ReadUInt16LittleEndian(source)
        : BinaryPrimitives.ReadUInt32LittleEndian(source);
}
