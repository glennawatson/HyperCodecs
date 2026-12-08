// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks that refined dictionary glyphs of several heights, widths and variants decode to the exact source pages.</summary>
public sealed class Jbig2RefinedDictionaryOrderTests
{
    /// <summary>The spacing between glyph origins.</summary>
    private const int Cell = 21;

    /// <summary>The number of cells across the page.</summary>
    private const int Columns = 27;

    /// <summary>The number of cells down the page.</summary>
    private const int Rows = 17;

    /// <summary>The checkerboard step.</summary>
    private const int Two = 2;

    /// <summary>The number of rectangle shapes.</summary>
    private const int Shapes = 3;

    /// <summary>The number of corner variants of the first shape.</summary>
    private const int Corners = 2;

    /// <summary>The widths of the shapes.</summary>
    private static readonly int[] ShapeWidths = [17, 19, 17];

    /// <summary>The heights of the shapes.</summary>
    private static readonly int[] ShapeHeights = [15, 15, 17];

    /// <summary>Exports every distinct variant once and reconstructs both pages exactly.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after the pages are compared.</returns>
    [Test]
    public async Task EncodeDictionaryRefinedEmbeddedBilevel_VariantsOfSeveralSizes_ReconstructsBothPages(CancellationToken cancellationToken)
    {
        var size = new ImageSize(Columns * Cell, Rows * Cell);
        var plain = Page(size, variants: false);
        var varied = Page(size, variants: true);
        var globals = new ArrayBufferWriter<byte>();
        var first = new ArrayBufferWriter<byte>();
        var second = new ArrayBufferWriter<byte>();
        var result = Jbig2Images.EncodeDictionaryRefinedEmbeddedBilevel([new(plain, size, first), new(varied, size, second)], globals, 1, cancellationToken);
        await Assert.That(result).IsEqualTo(Jbig2BilevelEncoding.SharedLossless);
        await Assert.That(Decode(first, globals, plain, size, cancellationToken)).IsEquivalentTo(plain);
        await Assert.That(Decode(second, globals, varied, size, cancellationToken)).IsEquivalentTo(varied);
    }

    /// <summary>Draws a grid of rectangles, optionally with one missing corner pixel.</summary>
    /// <param name="size">The page size.</param>
    /// <param name="variants">Whether each rectangle misses a corner.</param>
    /// <returns>The white-one packed page.</returns>
    private static byte[] Page(ImageSize size, bool variants)
    {
        var pixels = new byte[BilevelBitmap.GetLength(size)];
        pixels.AsSpan().Fill(byte.MaxValue);
        var stride = BilevelBitmap.GetStride(size.Width);
        for (var row = 0; row < Rows; row++)
        {
            for (var column = 0; column < Columns; column++)
            {
                var shape = (row + column) % Shapes;
                var corner = variants ? (shape == 0 ? (column / Shapes) % Corners : 0) + 1 : 0;
                Draw(pixels, stride, new(column * Cell, row * Cell), shape, corner);
            }
        }

        return pixels;
    }

    /// <summary>Draws one rectangle and removes a corner pixel when requested.</summary>
    /// <param name="pixels">The white-one page.</param>
    /// <param name="stride">The bytes in a row.</param>
    /// <param name="origin">The top-left of the cell.</param>
    /// <param name="shape">The rectangle shape.</param>
    /// <param name="corner">Zero for the plain checkerboard, otherwise which extra top-row pixel to add.</param>
    private static void Draw(Span<byte> pixels, int stride, (int X, int Y) origin, int shape, int corner)
    {
        var width = ShapeWidths[shape];
        var height = ShapeHeights[shape];
        for (var y = 0; y < height; y++)
        {
            var line = pixels.Slice((origin.Y + y) * stride, stride);
            for (var x = y % Two; x < width; x += Two)
            {
                BilevelBitmap.Write(line, origin.X + x, false);
            }
        }

        if (corner != 0)
        {
            BilevelBitmap.Write(pixels.Slice(origin.Y * stride, stride), origin.X + (corner * Two) - 1, false);
        }
    }

    /// <summary>Decodes a page written against the globals.</summary>
    /// <param name="page">The page stream.</param>
    /// <param name="globals">The global stream.</param>
    /// <param name="expected">The source page, which supplies the padding bits.</param>
    /// <param name="size">The page size.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed page.</returns>
    private static byte[] Decode(ArrayBufferWriter<byte> page, ArrayBufferWriter<byte> globals, byte[] expected, ImageSize size, CancellationToken cancellationToken)
    {
        var decoded = new byte[expected.Length];
        Jbig2Images.DecodeEmbeddedBilevel(page.WrittenSpan, globals.WrittenSpan, size, decoded, cancellationToken);

        // The padding bits of each row are not part of the image.
        var stride = BilevelBitmap.GetStride(size.Width);
        var mask = (byte)(byte.MaxValue << (-size.Width & (PackedRegionRows.BytePixels - 1)));
        for (var last = stride - 1; last < expected.Length; last += stride)
        {
            decoded[last] |= (byte)(expected[last] & ~mask);
        }

        return decoded;
    }
}
