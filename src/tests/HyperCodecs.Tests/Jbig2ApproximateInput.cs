// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Builds connected glyphs with controlled, independently countable pixel differences.</summary>
internal static class Jbig2ApproximateInput
{
    /// <summary>The horizontal and vertical spacing between glyph origins.</summary>
    internal const int Cell = 21;

    /// <summary>The width of a trimmed glyph.</summary>
    private const int GlyphWidth = 17;

    /// <summary>The height of a trimmed glyph.</summary>
    private const int GlyphHeight = 15;

    /// <summary>Draws repeated checkerboards with optional extra black pixels in the top row.</summary>
    /// <param name="size">The visible dimensions, a multiple of the cell size.</param>
    /// <param name="variants">The cyclic list of masks selecting optional top-row pixels.</param>
    /// <param name="cancellationToken">Cancels synthetic page construction.</param>
    /// <returns>The packed PDF samples.</returns>
    internal static byte[] Make(ImageSize size, ReadOnlySpan<byte> variants, CancellationToken cancellationToken)
    {
        var pixels = new byte[BilevelBitmap.GetLength(size)];
        pixels.AsSpan().Fill(byte.MaxValue);
        var stride = BilevelBitmap.GetStride(size.Width);
        var glyph = 0;
        for (var y = 0; y <= size.Height - Cell; y += Cell)
        {
            for (var x = 0; x <= size.Width - Cell; x += Cell)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Draw(pixels, stride, new(x + 1, y + 1), variants[glyph % variants.Length]);
                glyph++;
            }
        }

        return pixels;
    }

    /// <summary>Counts visible differences in each individual glyph cell.</summary>
    /// <param name="original">The source page pixels.</param>
    /// <param name="decoded">The decoded page pixels.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="limit">The maximum difference in any cell.</param>
    /// <param name="cancellationToken">Cancels comparison.</param>
    /// <returns>True if every cell retains the correct bound.</returns>
    internal static bool Within(ReadOnlySpan<byte> original, ReadOnlySpan<byte> decoded, ImageSize size, int limit, CancellationToken cancellationToken)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        for (var y = 0; y <= size.Height - Cell; y += Cell)
        {
            for (var x = 0; x <= size.Width - Cell; x += Cell)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (CountCell(original, decoded, stride, new(x, y)) > limit)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Draws a single 8-connected glyph with unchanged bounding dimensions.</summary>
    /// <param name="pixels">The white-one destination samples.</param>
    /// <param name="stride">The bytes in one scan line.</param>
    /// <param name="point">The top-left position of the glyph.</param>
    /// <param name="variant">The bit mask of additional black pixels in its top row.</param>
    private static void Draw(Span<byte> pixels, int stride, TextPoint point, byte variant)
    {
        const int Two = 2;
        for (var row = 0; row < GlyphHeight; row++)
        {
            var line = pixels.Slice((point.Across + row) * stride, stride);
            for (var column = row % Two; column < GlyphWidth; column += Two)
            {
                BilevelBitmap.Write(line, point.Along + column, false);
            }
        }

        var first = pixels.Slice(point.Across * stride, stride);
        for (var bits = (uint)variant; bits != 0; bits &= bits - 1)
        {
            var index = BitOperations.TrailingZeroCount(bits);
            BilevelBitmap.Write(first, point.Along + (index * Two) + 1, false);
        }
    }

    /// <summary>Counts all differing samples in one cell, including the white margin.</summary>
    /// <param name="left">The original visible page.</param>
    /// <param name="right">The reconstructed page.</param>
    /// <param name="stride">The length of one packed scan line.</param>
    /// <param name="point">The top-left cell origin.</param>
    /// <returns>The number of different visible samples.</returns>
    private static int CountCell(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, int stride, TextPoint point)
    {
        var difference = 0;
        for (var row = point.Across; row < point.Across + Cell; row++)
        {
            for (var column = point.Along; column < point.Along + Cell; column++)
            {
                difference += BilevelBitmap.Get(left, stride, column, row) ^ BilevelBitmap.Get(right, stride, column, row);
            }
        }

        return difference;
    }
}
