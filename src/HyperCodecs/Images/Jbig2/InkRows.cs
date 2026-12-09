// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Scans and modifies packed runs in most-significant-bit-first rows.</summary>
internal static class InkRows
{
    /// <summary>The number of pixels in one byte.</summary>
    private const int BytePixels = PackedRegionRows.BytePixels;

    /// <summary>The number of bits above the low byte of a 32-bit word.</summary>
    private const int ByteLeadingBits = (sizeof(uint) - 1) * BytePixels;

    /// <summary>Locates the next pixel of the selected colour, at or after the start.</summary>
    /// <param name="row">The packed row.</param>
    /// <param name="start">The first column to inspect.</param>
    /// <param name="limit">The first column outside the search.</param>
    /// <param name="skip">The repeated byte representing the sample to skip.</param>
    /// <returns>The column, or the limit when not found.</returns>
    internal static int Find(ReadOnlySpan<byte> row, int start, int limit, byte skip)
    {
        if (start >= limit)
        {
            return limit;
        }

        var byteIndex = start / BytePixels;
        var mask = byte.MaxValue >> (start % BytePixels);
        var first = (uint)((row[byteIndex] ^ skip) & mask);
        if (first != 0)
        {
            return Math.Min(limit, ToColumn(byteIndex, first));
        }

        var tail = row[(byteIndex + 1)..BilevelBitmap.GetStride(limit)];
        var next = tail.IndexOfAnyExcept(skip);
        return next < 0 ? limit : Math.Min(limit, ToColumn(byteIndex + 1 + next, (uint)(tail[next] ^ skip)));
    }

    /// <summary>Removes the horizontal ink run containing a known black seed.</summary>
    /// <param name="row">The packed row to consume.</param>
    /// <param name="width">The visible row width.</param>
    /// <param name="seed">A known black column.</param>
    /// <param name="y">The row's coordinate.</param>
    /// <param name="mayExtendLeft">Whether the pixel before the seed can also be black.</param>
    /// <returns>The extent of the removed run.</returns>
    internal static InkRun Take(Span<byte> row, int width, int seed, int y, bool mayExtendLeft)
    {
        var left = mayExtendLeft ? FindLeft(row, seed) : seed;
        var right = Find(row, seed + 1, width, 0);
        Set(row, left, right);
        return new(left, right, y);
    }

    /// <summary>Sets a pixel interval without changing the surrounding or padding bits.</summary>
    /// <param name="row">The packed target row.</param>
    /// <param name="left">The first target column.</param>
    /// <param name="right">The first column after the target interval.</param>
    internal static void Set(Span<byte> row, int left, int right)
    {
        var first = left / BytePixels;
        var last = (right - 1) / BytePixels;
        var starts = byte.MaxValue >> (left % BytePixels);
        var ends = byte.MaxValue << ((-right) & (BytePixels - 1));
        if (first == last)
        {
            row[first] |= (byte)(starts & ends);
            return;
        }

        row[first] |= (byte)starts;
        row[(first + 1)..last].Fill(byte.MaxValue);
        row[last] |= (byte)ends;
    }

    /// <summary>Locates the left edge of the run containing a marked pixel.</summary>
    /// <param name="row">The packed row.</param>
    /// <param name="seed">A black column in the run.</param>
    /// <returns>The run's first black column.</returns>
    private static int FindLeft(ReadOnlySpan<byte> row, int seed)
    {
        var byteIndex = seed / BytePixels;
        var white = (uint)(row[byteIndex] & ~(byte.MaxValue >> (seed % BytePixels)));
        if (white != 0)
        {
            return (byteIndex * BytePixels) + (BytePixels - BitOperations.TrailingZeroCount(white));
        }

        var previous = byteIndex - 1;
        if (previous >= 0 && row[previous] == 0)
        {
            previous = row[..previous].LastIndexOfAnyExcept((byte)0);
        }

        return previous < 0 ? 0 : ((previous + 1) * BytePixels) - BitOperations.TrailingZeroCount((uint)row[previous]);
    }

    /// <summary>Converts the first set bit of a packed byte to its column.</summary>
    /// <param name="index">The byte index in the row.</param>
    /// <param name="bits">The nonzero byte with the target bits.</param>
    /// <returns>The first target column.</returns>
    private static int ToColumn(int index, uint bits) => (index * BytePixels) + (BitOperations.LeadingZeroCount(bits) - ByteLeadingBits);
}
