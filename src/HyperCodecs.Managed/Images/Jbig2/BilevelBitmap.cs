// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Addresses black-one pixels in a byte-aligned, most-significant-bit first bitmap.</summary>
internal static class BilevelBitmap
{
    /// <summary>The log base two of the number of pixels in a packed byte.</summary>
    private const int ByteShift = 3;

    /// <summary>The bits selecting the pixel position within a packed byte.</summary>
    private const int BitMask = 7;

    /// <summary>Computes the number of bytes in a row, including padding.</summary>
    /// <param name="width">The number of pixels in the row.</param>
    /// <returns>The packed row stride.</returns>
    internal static int GetStride(int width) => ((width - 1) >> ByteShift) + 1;

    /// <summary>Checks that a nonempty packed bitmap fits in a single buffer.</summary>
    /// <param name="size">The visible bitmap dimensions.</param>
    /// <returns>The packed byte count including row padding.</returns>
    /// <exception cref="InvalidDataException">The dimensions are empty or the bitmap is too large.</exception>
    internal static int GetLength(ImageSize size)
    {
        var stride = GetStride(size.Width);
        if (size.Width <= 0 || size.Height <= 0 || stride > Array.MaxLength / size.Height)
        {
            throw new InvalidDataException("The packed JBIG2 bitmap dimensions are invalid.");
        }

        return stride * size.Height;
    }

    /// <summary>Reads a pixel from a byte-aligned row.</summary>
    /// <param name="bitmap">The packed bitmap.</param>
    /// <param name="stride">The number of bytes per row.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>One for black; zero for white.</returns>
    internal static int Get(ReadOnlySpan<byte> bitmap, int stride, int x, int y) =>
        (bitmap[(y * stride) + (x >> ByteShift)] >> (BitMask - (x & BitMask))) & 1;

    /// <summary>Sets a black pixel in a zero-initialized packed row.</summary>
    /// <param name="row">The packed row.</param>
    /// <param name="x">The column.</param>
    /// <param name="value">One for black; zero for white.</param>
    internal static void Set(Span<byte> row, int x, int value) =>
        row[x >> ByteShift] |= (byte)(value << (BitMask - (x & BitMask)));

    /// <summary>Overwrites a pixel without changing the other pixels in its packed byte.</summary>
    /// <param name="row">The packed row.</param>
    /// <param name="x">The column.</param>
    /// <param name="black">Whether to set the black bit.</param>
    internal static void Write(Span<byte> row, int x, bool black)
    {
        var mask = 1 << (BitMask - (x & BitMask));
        ref var value = ref row[x >> ByteShift];
        value = (byte)((value & ~mask) | (black ? mask : 0));
    }
}
