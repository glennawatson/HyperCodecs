// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Builds original packed rasters for comparing actual JBIG2 segment lengths.</summary>
internal static class Jbig2SizeSelectionInput
{
    /// <summary>Creates a white page filled with translated copies of a connected checkerboard glyph.</summary>
    /// <param name="size">The dimensions of the packed page.</param>
    /// <param name="offset">The column of the first glyph.</param>
    /// <returns>The packed white-one samples.</returns>
    internal static byte[] RepeatedMarks(ImageSize size, int offset)
    {
        const int GlyphWidth = 13;
        const int GlyphHeight = 11;
        const int Step = 17;
        const int AlternatingMask = 1;
        var pixels = new byte[BilevelBitmap.GetLength(size)];
        pixels.AsSpan().Fill(byte.MaxValue);
        var stride = BilevelBitmap.GetStride(size.Width);
        for (var y = 0; y <= size.Height - GlyphHeight; y += Step)
        {
            for (var deltaY = 0; deltaY < GlyphHeight; deltaY++)
            {
                var row = pixels.AsSpan((y + deltaY) * stride, stride);
                for (var x = offset; x <= size.Width - GlyphWidth; x += Step)
                {
                    for (var deltaX = deltaY & AlternatingMask; deltaX < GlyphWidth; deltaX += AlternatingMask + 1)
                    {
                        BilevelBitmap.Write(row, x + deltaX, false);
                    }
                }
            }
        }

        return pixels;
    }

    /// <summary>Tiles a connected mark whose varying rows favour sharing the actual bitmap.</summary>
    /// <param name="size">The dimensions of the packed page.</param>
    /// <returns>The packed white-one samples.</returns>
    internal static byte[] RepeatedTexturedMark(ImageSize size)
    {
        const int GlyphRowBytes = 3;
        const int GlyphRows = 17;
        const int BlankRows = 2;
        const int BlackRowStep = 2;
        const int VerticalPitch = GlyphRows + BlankRows;
        const int HorizontalPitch = GlyphRowBytes + 1;
        Span<byte> glyph = stackalloc byte[GlyphRowBytes * GlyphRows];
        new SeededRandom(GlyphRows).NextBytes(glyph);
        for (var row = 0; row < GlyphRows; row += BlackRowStep)
        {
            glyph.Slice(row * GlyphRowBytes, GlyphRowBytes).Clear();
        }

        var stride = BilevelBitmap.GetStride(size.Width);
        var completeBytes = size.Width / PackedRegionRows.BytePixels;
        var pixels = new byte[BilevelBitmap.GetLength(size)];
        pixels.AsSpan().Fill(byte.MaxValue);
        for (var y = 0; y <= size.Height - GlyphRows; y += VerticalPitch)
        {
            for (var row = 0; row < GlyphRows; row++)
            {
                var source = glyph.Slice(row * GlyphRowBytes, GlyphRowBytes);
                var destination = pixels.AsSpan((y + row) * stride, completeBytes);
                for (var column = 0; column <= completeBytes - GlyphRowBytes; column += HorizontalPitch)
                {
                    source.CopyTo(destination[column..]);
                }
            }
        }

        return pixels;
    }
}
