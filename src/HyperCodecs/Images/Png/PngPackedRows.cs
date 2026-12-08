// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>Places original PNG samples in packed output without colour or precision conversion.</summary>
internal static class PngPackedRows
{
    /// <summary>The number of bit positions used to address a byte.</summary>
    private const int ByteShift = 3;

    /// <summary>Copies a full scanline or scatters one Adam7 scanline (PNG §7.2 and §8.2).</summary>
    /// <param name="source">The reconstructed scanline without the filter tag.</param>
    /// <param name="row">The start of the full output row.</param>
    /// <param name="header">The image sample layout.</param>
    /// <param name="scanline">The position and spacing of the pass samples.</param>
    internal static void Write(ReadOnlySpan<byte> source, Span<byte> row, PngHeader header, PngPassScanline scanline)
    {
        row = row[..(int)header.RowBytes(header.Size.Width)];
        var narrow = header.Depth < PngHeader.ByteBits;
        if (scanline.Step == 1)
        {
            source.CopyTo(row);
        }
        else if (narrow)
        {
            ScatterPacked(source, row, scanline, header.Depth);
        }
        else if (header.FilterStride == 1)
        {
            ScatterBytes(source, row, scanline);
        }
        else
        {
            ScatterPixels(source, row, scanline, header.FilterStride);
        }

        if (narrow)
        {
            ClearPadding(row, header.Size.Width, header.Depth);
        }
    }

    /// <summary>Places byte-sized samples without slicing once per pixel.</summary>
    /// <param name="source">The adjacent samples in the pass.</param>
    /// <param name="row">The full output row.</param>
    /// <param name="scanline">The output positions of the samples.</param>
    private static void ScatterBytes(ReadOnlySpan<byte> source, Span<byte> row, PngPassScanline scanline)
    {
        var index = PngAlternatingSamples.Write(source, row, scanline, PngHeader.ByteBits);
        for (; index < scanline.Width; index++)
        {
            row[scanline.X + (index * scanline.Step)] = source[index];
        }
    }

    /// <summary>Writes complete byte-aligned pixels without changing samples from other passes.</summary>
    /// <param name="source">The adjacent pixels of the pass.</param>
    /// <param name="row">The full image row.</param>
    /// <param name="scanline">The horizontal position and spacing of samples.</param>
    /// <param name="pixelBytes">The number of bytes in one pixel.</param>
    private static void ScatterPixels(ReadOnlySpan<byte> source, Span<byte> row, PngPassScanline scanline, int pixelBytes)
    {
        for (var index = 0; index < scanline.Width; index++)
        {
            var offset = (scanline.X + (index * scanline.Step)) * pixelBytes;
            source.Slice(index * pixelBytes, pixelBytes).CopyTo(row[offset..]);
        }
    }

    /// <summary>Replaces each selected bit field, preserving the other samples in the byte.</summary>
    /// <param name="source">The packed grayscale samples or palette indices.</param>
    /// <param name="row">The full image row.</param>
    /// <param name="scanline">The horizontal position and spacing of samples.</param>
    /// <param name="depth">The width of one packed sample.</param>
    private static void ScatterPacked(ReadOnlySpan<byte> source, Span<byte> row, PngPassScanline scanline, int depth)
    {
        var mask = (1 << depth) - 1;
        var high = PngHeader.ByteBits - depth;
        var first = PngAlternatingSamples.Write(source, row, scanline, depth);
        var step = scanline.Step * depth;
        var inputBit = (long)first * depth;
        var outputBit = ((long)first * step) + (scanline.X * depth);
        for (var index = first; index < scanline.Width; index++)
        {
            var shift = high - (int)(outputBit & (PngHeader.ByteBits - 1));
            var sourceShift = high - (int)(inputBit & (PngHeader.ByteBits - 1));
            var value = (source[(int)(inputBit >> ByteShift)] >> sourceShift) & mask;
            ref var output = ref row[(int)(outputBit >> ByteShift)];
            output = (byte)((output & ~(mask << shift)) | (value << shift));
            inputBit += depth;
            outputBit += step;
        }
    }

    /// <summary>Zeroes any bits after the last pixel without touching stride padding.</summary>
    /// <param name="row">The packed row without stride padding.</param>
    /// <param name="width">The number of pixels in the full row.</param>
    /// <param name="depth">The width of one packed sample.</param>
    private static void ClearPadding(Span<byte> row, int width, int depth)
    {
        var used = (width % (PngHeader.ByteBits / depth)) * depth;
        if (used != 0)
        {
            row[^1] &= (byte)(byte.MaxValue << (PngHeader.ByteBits - used));
        }
    }
}
