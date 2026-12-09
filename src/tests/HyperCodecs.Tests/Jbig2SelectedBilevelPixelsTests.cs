// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks the lossless test of substituted glyphs against hand-built layouts.</summary>
public sealed class Jbig2SelectedBilevelPixelsTests
{
    /// <summary>The width of a page of one packed byte.</summary>
    private const int ByteWidth = 8;

    /// <summary>The width of a page with a partial last byte.</summary>
    private const int NarrowWidth = 4;

    /// <summary>The width of a page of two packed bytes.</summary>
    private const int TwoByteWidth = 16;

    /// <summary>The number of rows of the tall page, which needs more scratch than a first rental holds.</summary>
    private const int TallRows = 64;

    /// <summary>The first pixel of a row, as a packed black-one byte.</summary>
    private const byte FirstPixel = 0x80;

    /// <summary>The second pixel of a row, as a packed black-one byte.</summary>
    private const byte SecondPixel = 0x40;

    /// <summary>Both first pixels of a row, as a packed black-one byte.</summary>
    private const byte BothPixels = 0xC0;

    /// <summary>The packed white-one row with the first two pixels black.</summary>
    private const byte TwoBlack = 0x3F;

    /// <summary>The second identifier of the layout.</summary>
    private const int Second = 1;

    /// <summary>The index of the substitute glyph, and the number of symbols that are not substitutes.</summary>
    private const int Third = 2;

    /// <summary>The number of glyph bitmaps in the arena.</summary>
    private const int Slots = 3;

    /// <summary>Accepts a substitution whose extra ink lies under another glyph, and reuses its scratch across pages.</summary>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>A task that completes after the pages are checked.</returns>
    [Test]
    public async Task Preserves_ExtraInkUnderAnotherGlyph_ReusesScratch(CancellationToken cancellationToken)
    {
        byte[]? scratch = null;
        try
        {
            await Assert.That(Check([TwoBlack], new(ByteWidth, 1), Jbig2SubstituteLayout.Covered, ref scratch, cancellationToken)).IsTrue();
            var tall = Tall();
            await Assert.That(Check(tall, new(ByteWidth, TallRows), Jbig2SubstituteLayout.Covered, ref scratch, cancellationToken)).IsTrue();
            await Assert.That(Check(tall, new(ByteWidth, TallRows), Jbig2SubstituteLayout.Covered, ref scratch, cancellationToken)).IsTrue();
        }
        finally
        {
            if (scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }
        }
    }

    /// <summary>Rejects a substitution whose extra ink changes the last byte of a row, or an earlier byte.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>A task that completes after the page is checked.</returns>
    [Test]
    [Arguments(NarrowWidth)]
    [Arguments(ByteWidth)]
    [Arguments(TwoByteWidth)]
    public async Task Preserves_ExtraInkOnWhitePage_ReturnsFalse(int width, CancellationToken cancellationToken)
    {
        byte[]? scratch = null;
        try
        {
            var white = new byte[BilevelBitmap.GetStride(width)];
            white.AsSpan().Fill(byte.MaxValue);
            await Assert.That(Check(white, new(width, 1), Jbig2SubstituteLayout.Extra, ref scratch, cancellationToken)).IsFalse();
        }
        finally
        {
            if (scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }
        }
    }

    /// <summary>Builds a white-one page of the tall size whose first row has two black pixels.</summary>
    /// <returns>The packed page.</returns>
    private static byte[] Tall()
    {
        var page = new byte[TallRows];
        page.AsSpan().Fill(byte.MaxValue);
        page[0] = TwoBlack;
        return page;
    }

    /// <summary>Runs the lossless test of one page for a layout.</summary>
    /// <param name="pixels">The white-one page.</param>
    /// <param name="size">The page size.</param>
    /// <param name="layout">The layout to build.</param>
    /// <param name="scratch">The reusable scratch.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>Whether the substitution preserves the page.</returns>
    private static bool Check(byte[] pixels, ImageSize size, Jbig2SubstituteLayout layout, ref byte[]? scratch, CancellationToken cancellationToken)
    {
        var page = new Jbig2BilevelPage(pixels, size, new ArrayBufferWriter<byte>());
        var original = new ImageSize(size.Width, 1);
        var stride = BilevelBitmap.GetStride(size.Width);
        var arena = new byte[stride * Slots];
        arena[0] = FirstPixel;
        arena[stride] = layout == Jbig2SubstituteLayout.Covered ? SecondPixel : (byte)0;
        arena[stride * Third] = layout == Jbig2SubstituteLayout.Covered ? BothPixels : FirstPixel;
        SharedSymbol[] symbols =
        [
            new(original, 0, stride, -1),
            new(original, stride, stride, -1),
            new(original, stride * Third, stride, -1),
        ];
        SharedSymbol[] retained = [symbols[0], symbols[Third]];
        GlyphReplacement[] replacements = [new(0, 0), new(~Second, 1)];
        SharedSymbolInstance[] instances = [new(0, 0, 0), new(0, 0, Second)];
        var view = new BilevelSymbolLayout([instances.Length], instances, symbols.AsSpan(0, Third), [0, Second], replacements, retained, arena);
        return SelectedBilevelPixels.Preserves(page, view, 0, ref scratch, cancellationToken);
    }
}
