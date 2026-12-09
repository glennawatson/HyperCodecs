// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the packed bitmap transfer record.</summary>
public sealed class WmfStretchDeviceIndependentBitmapTests
{
    /// <summary>The ColorRef of white.</summary>
    private const int WhiteColor = 0xFFFFFF;

    /// <summary>The width and height of the sample bitmap.</summary>
    private const int BitmapSide = 0x02;

    /// <summary>The scanline alignment mask.</summary>
    private const int RowAlignmentMask = 0x03;

    /// <summary>The bits in a 32-bit sample.</summary>
    private const int ThirtyTwoBits = 0x20;

    /// <summary>The bits in a 24-bit sample.</summary>
    private const int TwentyFourBits = 0x18;

    /// <summary>The bits in an 8-bit sample.</summary>
    private const int EightBits = 0x08;

    /// <summary>The offset of the bitmap in a transfer record.</summary>
    private const int BitmapOffset = 0x1C;

    /// <summary>The offset of the color usage word in a transfer record.</summary>
    private const int ColorUsageOffset = 0x0A;

    /// <summary>The offset of the compression word in a transfer record.</summary>
    private const int CompressionOffset = BitmapOffset + 0x10;

    /// <summary>The offset of the color count in a transfer record.</summary>
    private const int ColorCountOffset = BitmapOffset + 0x20;

    /// <summary>The compression method that stores channel masks.</summary>
    private const uint BitFields = 0x03;

    /// <summary>A raster operation other than SRCCOPY.</summary>
    private const uint NotSourceCopy = 0x00AA0029;

    /// <summary>The length of a bitmap core header.</summary>
    private const int CoreHeaderBytes = 0x0C;

    /// <summary>The number of operand bytes before the bitmap.</summary>
    private const int OperandBytes = 0x16;

    /// <summary>The number of bitmap bytes kept when the header is cut short.</summary>
    private const int HeaderCut = 0x0A;

    /// <summary>The page column of the doubled bitmap's last pixel.</summary>
    private const int LastScaledColumn = 0x03;

    /// <summary>Copies a bitmap one to one for each sample size.</summary>
    /// <param name="depth">The bits per sample.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ThirtyTwoBits)]
    [Arguments(TwentyFourBits)]
    public async Task Render_TopDownBitmap_CopiesTheRows(int depth, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Transfer(depth, -BitmapSide, [1, 1, BitmapSide, BitmapSide])), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(BitmapSide * BitmapSide);
        await Assert.That(At(pixels, 1, 1)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, BitmapSide, 1)).IsEqualTo(GreenPixel);
        await Assert.That(At(pixels, 1, BitmapSide)).IsEqualTo(BluePixel);
        await Assert.That(At(pixels, BitmapSide, BitmapSide)).IsEqualTo(WhitePixel);
    }

    /// <summary>Shows the stored rows in reverse for a bottom-up bitmap.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_BottomUpBitmap_ReversesTheRows(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Transfer(ThirtyTwoBits, BitmapSide, [0, 0, BitmapSide, BitmapSide])), cancellationToken);

        await Assert.That(At(pixels, 0, 0)).IsEqualTo(BluePixel);
        await Assert.That(At(pixels, 1, 1)).IsEqualTo(GreenPixel);
    }

    /// <summary>Repeats the nearest sample when the destination is larger than the bitmap.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_LargerDestination_RepeatsTheNearestSamples(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Transfer(ThirtyTwoBits, -BitmapSide, [0, 0, BitmapSide * BitmapSide, BitmapSide * BitmapSide])), cancellationToken);

        await Assert.That(At(pixels, 0, 0)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, 1, 1)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, LastScaledColumn, 0)).IsEqualTo(GreenPixel);
        await Assert.That(At(pixels, 0, LastScaledColumn)).IsEqualTo(BluePixel);
        await Assert.That(At(pixels, LastScaledColumn, LastScaledColumn)).IsEqualTo(WhitePixel);
    }

    /// <summary>Mirrors the bitmap when the mapping reverses an axis.</summary>
    /// <param name="mirrorColumns">Whether the horizontal axis is reversed instead of the vertical one.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Render_MirroredMapping_FlipsTheBitmap(bool mirrorColumns, CancellationToken cancellationToken)
    {
        byte[][] mirroring = mirrorColumns
            ? [Record(SetViewportOrigin, 0, Side - 1), Record(SetViewportExtent, Side, -Side)]
            : [Record(SetViewportOrigin, Side - 1, 0), Record(SetViewportExtent, -Side, Side)];
        var pixels = Render(Simple([.. mirroring, Transfer(ThirtyTwoBits, -BitmapSide, [0, 0, BitmapSide, BitmapSide])]), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(BitmapSide * BitmapSide);
        if (mirrorColumns)
        {
            await Assert.That(At(pixels, Side - BitmapSide - 1, 0)).IsEqualTo(GreenPixel);
            await Assert.That(At(pixels, Side - BitmapSide, 0)).IsEqualTo(RedPixel);
        }
        else
        {
            await Assert.That(At(pixels, 0, Side - BitmapSide - 1)).IsEqualTo(BluePixel);
            await Assert.That(At(pixels, 0, Side - BitmapSide)).IsEqualTo(RedPixel);
        }
    }

    /// <summary>Clips the copy at the page edge.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_BitmapPartlyOffThePage_CopiesTheVisiblePart(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Transfer(ThirtyTwoBits, -BitmapSide, [-1, -1, BitmapSide, BitmapSide])), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(1);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(WhitePixel);
    }

    /// <summary>Paints nothing when the destination misses the page.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_BitmapOutsideThePage_PaintsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Transfer(ThirtyTwoBits, -BitmapSide, [Side * BitmapSide, 0, BitmapSide, BitmapSide])), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Refuses pixel data that does not fill exactly the declared rows.</summary>
    /// <param name="delta">The change in the number of pixel bytes.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(1)]
    public async Task Render_PixelBytesNotMatchingTheRows_ThrowsInvalidData(int delta, CancellationToken cancellationToken)
    {
        var pixels = Pixels(ThirtyTwoBits / EightBits, BitmapSide, [RedColor, GreenColor], [BlueColor, WhiteColor]);
        var resized = new byte[pixels.Length + delta];
        pixels.AsSpan(0, Math.Min(pixels.Length, resized.Length)).CopyTo(resized);
        var file = Simple(Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], [0, 0, BitmapSide, BitmapSide], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, resized)));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses transfers that are not whole, uncompressed bitmaps copied with SRCCOPY.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("raster-operation")]
    [Arguments("color-usage")]
    [Arguments("source-origin")]
    [Arguments("source-width")]
    [Arguments("source-height")]
    [Arguments("core-header")]
    [Arguments("indexed")]
    [Arguments("bit-fields")]
    [Arguments("color-table")]
    public async Task Render_UnsupportedTransfer_ThrowsNotSupported(string kind, CancellationToken cancellationToken)
    {
        var good = Transfer(ThirtyTwoBits, -BitmapSide, [0, 0, BitmapSide, BitmapSide]);
        var record = kind switch
        {
            "raster-operation" => Stretch(NotSourceCopy, [BitmapSide, BitmapSide, 0, 0], [0, 0, BitmapSide, BitmapSide], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, Colors(ThirtyTwoBits))),
            "color-usage" => With(good, ColorUsageOffset, 1),
            "source-origin" => Stretch(SourceCopy, [BitmapSide, BitmapSide, 1, 0], [0, 0, BitmapSide, BitmapSide], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, Colors(ThirtyTwoBits))),
            "source-width" => Stretch(SourceCopy, [BitmapSide + 1, BitmapSide, 0, 0], [0, 0, BitmapSide, BitmapSide], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, Colors(ThirtyTwoBits))),
            "source-height" => Stretch(SourceCopy, [BitmapSide, BitmapSide + 1, 0, 0], [0, 0, BitmapSide, BitmapSide], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, Colors(ThirtyTwoBits))),
            "core-header" => Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], [0, 0, BitmapSide, BitmapSide], CoreBitmap()),
            "indexed" => With(good, BitmapOffset + 0x0E, EightBits),
            "bit-fields" => WithLong(good, CompressionOffset, BitFields),
            _ => With(good, ColorCountOffset, 1),
        };

        await Assert.That(() => Render(Simple(record), cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses transfers whose operands or bitmap header are cut short.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("operands")]
    [Arguments("empty-width")]
    [Arguments("empty-height")]
    [Arguments("header")]
    public async Task Render_TruncatedOrEmptyTransfer_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var record = kind switch
        {
            "operands" => Record(0x0F43, new byte[OperandBytes - 0x02]),
            "empty-width" => Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], [0, 0, 0, BitmapSide], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, Colors(ThirtyTwoBits))),
            "empty-height" => Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], [0, 0, BitmapSide, 0], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, Colors(ThirtyTwoBits))),
            _ => Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], [0, 0, BitmapSide, BitmapSide], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, Colors(ThirtyTwoBits))[..HeaderCut]),
        };

        await Assert.That(() => Render(Simple(record), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses transfers with a negative destination extent.</summary>
    /// <param name="width">The destination width.</param>
    /// <param name="height">The destination height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-BitmapSide, BitmapSide)]
    [Arguments(BitmapSide, -BitmapSide)]
    public async Task Render_NegativeDestinationExtent_ThrowsNotSupported(int width, int height, CancellationToken cancellationToken)
    {
        var record = Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], [0, 0, width, height], Bitmap(BitmapSide, -BitmapSide, ThirtyTwoBits, Colors(ThirtyTwoBits)));

        await Assert.That(() => Render(Simple(record), cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Builds a transfer of the sample bitmap.</summary>
    /// <param name="depth">The bits per sample.</param>
    /// <param name="height">The signed bitmap height.</param>
    /// <param name="destination">The destination left, top, width and height.</param>
    /// <returns>The record.</returns>
    private static byte[] Transfer(int depth, int height, int[] destination) =>
        Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], destination, Bitmap(BitmapSide, height, depth, Colors(depth)));

    /// <summary>Builds the red, green, blue and white sample pixels.</summary>
    /// <param name="depth">The bits per sample.</param>
    /// <returns>The padded rows.</returns>
    private static byte[] Colors(int depth) => Pixels(depth / EightBits, BitmapSide, [RedColor, GreenColor], [BlueColor, WhiteColor]);

    /// <summary>Packs rows of ColorRef values into padded blue, green, red samples.</summary>
    /// <param name="sampleBytes">The bytes per sample.</param>
    /// <param name="width">The number of pixels in a row.</param>
    /// <param name="rows">The colors of each row.</param>
    /// <returns>The padded rows.</returns>
    private static byte[] Pixels(int sampleBytes, int width, params int[][] rows)
    {
        var stride = ((width * sampleBytes) + RowAlignmentMask) & ~RowAlignmentMask;
        var bytes = new byte[stride * rows.Length];
        for (var row = 0; row < rows.Length; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var color = rows[row][column];
                var offset = (row * stride) + (column * sampleBytes);
                bytes[offset] = (byte)(color >> 0x10);
                bytes[offset + 1] = (byte)(color >> 0x08);
                bytes[offset + 0x02] = (byte)color;
            }
        }

        return bytes;
    }

    /// <summary>Builds a bitmap with a 12-byte core header.</summary>
    /// <returns>The bitmap.</returns>
    private static byte[] CoreBitmap()
    {
        var bitmap = new byte[CoreHeaderBytes + Colors(TwentyFourBits).Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bitmap, CoreHeaderBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap.AsSpan(0x04), BitmapSide);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap.AsSpan(0x06), BitmapSide);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap.AsSpan(0x08), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap.AsSpan(0x0A), TwentyFourBits);
        Colors(TwentyFourBits).CopyTo(bitmap, CoreHeaderBytes);
        return bitmap;
    }
}
