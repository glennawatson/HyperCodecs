// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Pict.PictTestFile;

namespace HyperCodecs.Tests.Pict;

/// <summary>Checks the CopyBits operations: bitmaps, indexed PixMaps and direct PixMaps.</summary>
public sealed class PictBitmapsTests
{
    /// <summary>The width of the row that needs a two-byte packed length.</summary>
    private const int WideRow = 256;

    /// <summary>The operation code of a packed bitmap.</summary>
    private const int PackedBitMap = 0x98;

    /// <summary>The operation code of a packed bitmap with a mask.</summary>
    private const int PackedBitMapWithMask = 0x99;

    /// <summary>The operation code of a bitmap with a mask.</summary>
    private const int BitMapWithMask = 0x91;

    /// <summary>The operation code of a direct PixMap.</summary>
    private const int DirectBits = 0x9A;

    /// <summary>The pixel size of an eight-bit indexed PixMap.</summary>
    private const int EightBits = 0x08;

    /// <summary>The pixel type of a direct PixMap.</summary>
    private const int DirectType = 0x10;

    /// <summary>The pixel size of a direct word.</summary>
    private const int WordBits = 0x10;

    /// <summary>The pixel size of a direct long.</summary>
    private const int LongBits = 0x20;

    /// <summary>The component size of a five-bit channel.</summary>
    private const int FiveBits = 0x05;

    /// <summary>The ditherCopy transfer mode.</summary>
    private const int DitherCopy = 0x40;

    /// <summary>The color table flag that marks a device table.</summary>
    private const int DeviceTable = 0x8000;

    /// <summary>The pixel with alpha 0x80 and channels 1, 2 and 3.</summary>
    private const uint TranslucentPixel = 0x80030201;

    /// <summary>The opaque pixel with channels 1, 2 and 3.</summary>
    private const uint FirstOpaquePixel = 0xFF030201;

    /// <summary>The opaque pixel with channels 4, 5 and 6.</summary>
    private const uint SecondOpaquePixel = 0xFF060504;

    /// <summary>The pixel with alpha 0xFF and channels 4, 5 and 6.</summary>
    private const uint SecondTranslucentPixel = 0xFF060504;

    /// <summary>The width and height of the four-row mono sample.</summary>
    private const int MonoHeight = 0x04;

    /// <summary>Clips a bitmap to the region that follows the destination of an odd operation code.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BitMapWithMask_ClipsToTheRegion(CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { OperationCode = BitMapWithMask, RowBytes = 0x02, Bounds = [0, 0, 1, 0x08], Mask = [0, 0x02, 1, 0x06], Rows = [0xFF, 0x00] };
        var pixels = Render(Picture([0, 0, 1, 0x08], spec.Build()), cancellationToken);

        await Assert.That(At(pixels, 0x08, 1, 0)).IsEqualTo(WhitePixel);
        await Assert.That(At(pixels, 0x08, 0x02, 0)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 0x08, 0x05, 0)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 0x08, 0x06, 0)).IsEqualTo(WhitePixel);
    }

    /// <summary>Expands a packed bitmap whose rows hold a repeated byte.</summary>
    /// <param name="operationCode">The packed bitmap operation code.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PackedBitMap)]
    [Arguments(PackedBitMapWithMask)]
    public async Task Decode_PackedBitMap_ExpandsTheRepeatedByte(int operationCode, CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { OperationCode = operationCode, RowBytes = 0x08, Bounds = [0, 0, 1, 0x10], Mask = [0, 0, 1, 0x10], Rows = [0x02, 0xF9, 0xFF] };
        var pixels = Render(Picture([0, 0, 1, 0x10], spec.Build()), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(0x10);
        await Assert.That(At(pixels, 0x10, 0x0F, 0)).IsEqualTo(BlackPixel);
    }

    /// <summary>Reads raw rows of eight bytes or more when the operation code is not a packed one.</summary>
    /// <param name="operationCode">The unpacked bitmap operation code.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x90)]
    [Arguments(BitMapWithMask)]
    public async Task Decode_UnpackedBitMapWithWideRows_ReadsRawRows(int operationCode, CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { OperationCode = operationCode, RowBytes = 0x08, Bounds = [0, 0, 1, 0x10], Mask = [0, 0, 1, 0x10], Rows = [.. Enumerable.Repeat(byte.MaxValue, 0x08)] };
        var pixels = Render(Picture([0, 0, 1, 0x10], spec.Build()), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(0x10);
    }

    /// <summary>Reads a two-byte packed length for rows that are 251 bytes or wider.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_WideIndexedRow_ReadsAWordLength(CancellationToken cancellationToken)
    {
        var spec = IndexedSpec(WideRow, 0, [0, 0, 1, WideRow], [0x00, 0x04, 0x81, 0x01, 0x81, 0x02]) with { OperationCode = PackedBitMap };
        var pixels = Render(Picture([0, 0, 1, WideRow], spec.Build()), cancellationToken);

        await Assert.That(At(pixels, WideRow, 0, 0)).IsEqualTo(GreenPixel);
        await Assert.That(At(pixels, WideRow, 0x7F, 0)).IsEqualTo(GreenPixel);
        await Assert.That(At(pixels, WideRow, 0x80, 0)).IsEqualTo(BluePixel);
        await Assert.That(At(pixels, WideRow, WideRow - 1, 0)).IsEqualTo(BluePixel);
    }

    /// <summary>Uses the entry position instead of its value for a device color table.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DeviceColorTable_UsesEntryPositions(CancellationToken cancellationToken)
    {
        var spec = IndexedSpec(0x04, DeviceTable, [0, 0, 1, 0x04], [0x00, 0x01, 0x02, 0x01]) with
        {
            Palette = [[0x07, 0xFF, 0, 0], [0x09, 0, 0xFF, 0], [0x0B, 0, 0, 0xFF]],
        };
        var pixels = Render(Picture([0, 0, 1, 0x04], spec.Build()), cancellationToken);

        await Assert.That(At(pixels, 0x04, 0, 0)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, 0x04, 1, 0)).IsEqualTo(GreenPixel);
        await Assert.That(At(pixels, 0x04, 0x02, 0)).IsEqualTo(BluePixel);
        await Assert.That(At(pixels, 0x04, 0x03, 0)).IsEqualTo(GreenPixel);
    }

    /// <summary>Refuses color tables with too many entries, indices out of range or repeated indices.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("too-many")]
    [Arguments("out-of-range")]
    [Arguments("repeated")]
    public async Task Decode_DamagedColorTable_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        int[][] palette = kind switch
        {
            "too-many" => [[0, 0xFF, 0, 0], [1, 0, 0xFF, 0], [0x02, 0, 0, 0xFF]],
            "out-of-range" => [[0, 0xFF, 0, 0], [0x02, 0, 0xFF, 0]],
            _ => [[0, 0xFF, 0, 0], [0, 0, 0xFF, 0]],
        };
        var spec = new PictBitmapSpec { PixelMap = true, RowBytes = 1, PixelSize = 1, Palette = palette, Rows = [0x00] };

        await Assert.That(() => Render(Picture([0, 0, 1, 1], spec.Build()), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a pixel whose index has no color table entry.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PixelWithoutPaletteEntry_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { PixelMap = true, RowBytes = 1, Bounds = [0, 0, 1, 0x04], PixelSize = 0x02, ComponentSize = 0x02, Palette = [[0, 0xFF, 0, 0], [1, 0, 0xFF, 0]], Rows = [0xC0] };

        await Assert.That(() => Render(Picture([0, 0, 1, 0x04], spec.Build()), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses indexed layouts that are not one tightly packed index per pixel.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("depth")]
    [Arguments("type")]
    [Arguments("components")]
    [Arguments("packing")]
    [Arguments("component-size")]
    public async Task Decode_UnsupportedIndexedLayout_ThrowsNotSupported(string kind, CancellationToken cancellationToken)
    {
        var spec = IndexedSpec(1, 0, [0, 0, 1, 1], [0x00]);
        spec = kind switch
        {
            "depth" => spec with { PixelSize = 0x03, ComponentSize = 0x03 },
            "type" => spec with { PixelType = 1 },
            "components" => spec with { Components = 0x02 },
            "packing" => spec with { PackType = 1 },
            _ => spec with { ComponentSize = 0x04 },
        };

        await Assert.That(() => Render(Picture([0, 0, 1, 1], spec.Build()), cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses rasters with no pixels or a stride that cannot hold a row.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("empty-bounds")]
    [Arguments("no-stride")]
    [Arguments("short-stride")]
    public async Task Decode_RasterWithoutRoom_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var spec = kind switch
        {
            "empty-bounds" => new PictBitmapSpec { RowBytes = 1, Bounds = [0, 0, 0, 0x04] },
            "no-stride" => new PictBitmapSpec { RowBytes = 0, Bounds = [0, 0, 1, 0x04] },
            _ => new PictBitmapSpec { RowBytes = 1, Bounds = [0, 0, 1, 0x10] },
        };

        await Assert.That(() => Render(Picture([0, 0, 1, 1], spec.Build()), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a DirectBits operation that does not hold a PixMap.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DirectBitsWithoutPixMap_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { OperationCode = DirectBits, RowBytes = 1, Bounds = [0, 0, 1, 1] };

        await Assert.That(() => Render(Picture([0, 0, 1, 1], spec.Build()), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses direct layouts with an unsupported type, size, component count, packing or alignment.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("type")]
    [Arguments("size")]
    [Arguments("word-components")]
    [Arguments("word-component-size")]
    [Arguments("word-packing")]
    [Arguments("word-stride")]
    [Arguments("long-components")]
    [Arguments("long-component-size")]
    [Arguments("long-packing")]
    [Arguments("long-stride")]
    public async Task Decode_UnsupportedDirectLayout_ThrowsNotSupported(string kind, CancellationToken cancellationToken)
    {
        var word = DirectSpec(WordBits, FiveBits, 0x03, 1, 0x04, 1);
        var spec = kind switch
        {
            "type" => DirectSpec(LongBits, 0x08, 0x03, 1, 0x08, 0x02) with { PixelType = 0 },
            "size" => DirectSpec(EightBits, 0x08, 0x03, 1, 0x08, 0x02),
            "word-components" => word with { Components = 0x04 },
            "word-component-size" => word with { ComponentSize = 0x08 },
            "word-packing" => word with { PackType = 0x02 },
            "word-stride" => word with { RowBytes = 0x03 },
            "long-components" => DirectSpec(LongBits, 0x08, 0x02, 1, 0x08, 0x02),
            "long-component-size" => DirectSpec(LongBits, FiveBits, 0x03, 1, 0x08, 0x02),
            "long-packing" => DirectSpec(LongBits, 0x08, 0x03, 0x03, 0x08, 0x02),
            _ => DirectSpec(LongBits, 0x08, 0x03, 1, 0x05, 1),
        };

        await Assert.That(() => Render(Picture([0, 0, 1, 1], spec.Build()), cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes raw long pixels with and without an alpha channel.</summary>
    /// <param name="components">The component count.</param>
    /// <param name="expectedFirst">The expected first pixel.</param>
    /// <param name="expectedSecond">The expected second pixel.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x04, TranslucentPixel, SecondTranslucentPixel)]
    [Arguments(0x03, FirstOpaquePixel, SecondOpaquePixel)]
    public async Task Decode_RawDirectLongs_ReadsAlphaWhenPresent(int components, uint expectedFirst, uint expectedSecond, CancellationToken cancellationToken)
    {
        var first = components == 0x04 ? 0x80 : 0;
        var spec = DirectSpec(LongBits, 0x08, components, 1, 0x08, 0x02) with { Rows = [(byte)first, 1, 0x02, 0x03, 0xFF, 0x04, 0x05, 0x06] };
        var pixels = Render(Picture([0, 0, 1, 0x02], spec.Build()), cancellationToken);

        await Assert.That(At(pixels, 0x02, 0, 0)).IsEqualTo(expectedFirst);
        await Assert.That(At(pixels, 0x02, 1, 0)).IsEqualTo(expectedSecond);
    }

    /// <summary>Decodes unpadded RGB triplets.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RedGreenBlueTriplets_ReadsThreeBytesPerPixel(CancellationToken cancellationToken)
    {
        var spec = DirectSpec(LongBits, 0x08, 0x03, 0x02, 0x08, 0x02) with { Rows = [1, 0x02, 0x03, 0x04, 0x05, 0x06] };
        var pixels = Render(Picture([0, 0, 1, 0x02], spec.Build()), cancellationToken);

        await Assert.That(At(pixels, 0x02, 0, 0)).IsEqualTo(FirstOpaquePixel);
        await Assert.That(At(pixels, 0x02, 1, 0)).IsEqualTo(SecondOpaquePixel);
    }

    /// <summary>Decodes direct words with raw rows, literal runs and repeated runs.</summary>
    /// <param name="packType">The packing word.</param>
    /// <param name="repeated">Whether the row is one repeated word instead of four literal words.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, false)]
    [Arguments(0x03, false)]
    [Arguments(0, false)]
    [Arguments(0x03, true)]
    public async Task Decode_DirectWords_ExpandsRedGreenBlue555(int packType, bool repeated, CancellationToken cancellationToken)
    {
        var spec = DirectSpec(WordBits, FiveBits, 0x03, packType, 0x08, 0x04) with { Rows = WordRows(packType, repeated) };
        var pixels = Render(Picture([0, 0, 1, 0x04], spec.Build()), cancellationToken);

        await Assert.That(At(pixels, 0x04, 0, 0)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, 0x04, 0x03, 0)).IsEqualTo(repeated ? RedPixel : WhitePixel);
        await Assert.That(At(pixels, 0x04, 1, 0)).IsEqualTo(repeated ? RedPixel : GreenPixel);
        await Assert.That(At(pixels, 0x04, 0x02, 0)).IsEqualTo(repeated ? RedPixel : BluePixel);
    }

    /// <summary>Scales planar direct pixels sample by sample, with the packing word given or left to the default.</summary>
    /// <param name="components">The component count.</param>
    /// <param name="packType">The packing word.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x04, 0x04)]
    [Arguments(0x03, 0x04)]
    [Arguments(0x04, 0)]
    public async Task Decode_ScaledPlanes_RepeatsTheNearestSample(int components, int packType, CancellationToken cancellationToken)
    {
        byte[] alpha = [0x70, 0x71];
        byte[] colors = [1, 2, 3, 4, 5, 6];
        var planes = components == 0x04 ? alpha.Concat(colors).ToArray() : colors;
        var spec = DirectSpec(LongBits, 0x08, components, packType, 0x08, 0x02) with
        {
            Rows = [(byte)(planes.Length + 1), (byte)(planes.Length - 1), .. planes],
            Target = [0, 0, 1, 0x04],
        };
        var pixels = Render(Picture([0, 0, 1, 0x04], spec.Build()), cancellationToken);
        var firstAlpha = components == 0x04 ? 0x70U : 0xFFU;
        var secondAlpha = components == 0x04 ? 0x71U : 0xFFU;

        await Assert.That(At(pixels, 0x04, 0, 0)).IsEqualTo((firstAlpha << 0x18) | 0x050301U);
        await Assert.That(At(pixels, 0x04, 1, 0)).IsEqualTo((firstAlpha << 0x18) | 0x050301U);
        await Assert.That(At(pixels, 0x04, 0x02, 0)).IsEqualTo((secondAlpha << 0x18) | 0x060402U);
        await Assert.That(At(pixels, 0x04, 0x03, 0)).IsEqualTo((secondAlpha << 0x18) | 0x060402U);
    }

    /// <summary>Copies a cropped planar row without scaling it.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CroppedPlanes_CopiesTheVisibleColumns(CancellationToken cancellationToken)
    {
        byte[] planes = [0xA0, 0xA1, 0xA2, 0xA3, 1, 2, 3, 4, 5, 6, 7, 8, 9, 0x0A, 0x0B, 0x0C];
        var spec = DirectSpec(LongBits, 0x08, 0x04, 0x04, 0x10, 0x04) with
        {
            Rows = [0x11, 0x0F, .. planes],
            Source = [0, 1, 1, 0x03],
            Target = [0, 0x05, 1, 0x07],
        };
        var pixels = Render(Picture([0, 0, 1, 0x08], spec.Build()), cancellationToken);

        await Assert.That(At(pixels, 0x08, 0x05, 0)).IsEqualTo(0xA10A0602U);
        await Assert.That(At(pixels, 0x08, 0x06, 0)).IsEqualTo(0xA20B0703U);
        await Assert.That(At(pixels, 0x08, 0x04, 0)).IsEqualTo(WhitePixel);
    }

    /// <summary>Refuses transfer modes other than srcCopy and ditherCopy and accepts ditherCopy.</summary>
    /// <param name="mode">The transfer mode.</param>
    /// <param name="supported">Whether the mode is accepted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(DitherCopy, true)]
    [Arguments(0x03, false)]
    public async Task Decode_TransferMode_RequiresACopy(int mode, bool supported, CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { RowBytes = 1, Bounds = [0, 0, 1, 1], Mode = mode, Rows = [0x80] };
        var picture = Picture([0, 0, 1, 1], spec.Build());

        if (supported)
        {
            await Assert.That(At(Render(picture, cancellationToken), 1, 0, 0)).IsEqualTo(BlackPixel);
        }
        else
        {
            await Assert.That(() => Render(picture, cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Refuses a source rectangle that is empty or outside the raster.</summary>
    /// <param name="width">The right edge of the source.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(0x09)]
    public async Task Decode_SourceOutsideTheRaster_ThrowsInvalidData(int width, CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { RowBytes = 1, Bounds = [0, 0, 1, 0x08], Source = [0, 0, 1, width], Rows = [0x80] };

        await Assert.That(() => Render(Picture([0, 0, 1, 0x08], spec.Build()), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Repeats source rows when the destination is taller and merges them when it is shorter.</summary>
    /// <param name="targetRows">The number of destination rows.</param>
    /// <param name="sourceRows">The number of source rows.</param>
    /// <param name="expectedRows">The expected colors of the destination rows, first as black then as background.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x04, 0x02, "BBRR")]
    [Arguments(0x02, 0x04, "BB")]
    public async Task Decode_VerticalScaling_SelectsTheMatchingRows(int targetRows, int sourceRows, string expectedRows, CancellationToken cancellationToken)
    {
        byte[] rows = [0xFF, 0x00, 0xFF, 0x00];
        var spec = new PictBitmapSpec { RowBytes = 1, Bounds = [0, 0, sourceRows, 0x08], Target = [0, 0, targetRows, 0x08], Rows = rows[..sourceRows] };
        var pixels = Render(Picture([0, 0, targetRows, 0x08], Color(RedGreenBlueBackgroundCode, 0xFF, 0, 0), spec.Build()), cancellationToken);

        for (var row = 0; row < expectedRows.Length; row++)
        {
            await Assert.That(At(pixels, 0x08, 0, row)).IsEqualTo(expectedRows[row] == 'B' ? BlackPixel : RedPixel);
        }
    }

    /// <summary>Skips the source rows outside the crop.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CroppedRows_SkipsTheRowsOutsideTheCrop(CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { RowBytes = 1, Bounds = [0, 0, MonoHeight, 0x08], Source = [1, 0, 0x03, 0x08], Target = [0, 0, 0x02, 0x08], Rows = [0xFF, 0x00, 0xFF, 0x00] };
        var pixels = Render(Picture([0, 0, 0x02, 0x08], Color(RedGreenBlueBackgroundCode, 0xFF, 0, 0), spec.Build()), cancellationToken);

        await Assert.That(At(pixels, 0x08, 0, 0)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, 0x08, 0, 1)).IsEqualTo(BlackPixel);
    }

    /// <summary>Reads the rows of a bitmap whose destination lies outside the picture.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DestinationOutsideTheFrame_ChangesNothing(CancellationToken cancellationToken)
    {
        var spec = new PictBitmapSpec { RowBytes = 1, Bounds = [0, 0, 0x02, 0x08], Target = [0x0A, 0x0A, 0x0C, 0x12], Rows = [0xFF, 0xFF] };
        var pixels = Render(Picture([0, 0, 0x02, 0x08], spec.Build()), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(0);
    }

    /// <summary>Builds the scan line of four direct words in the requested packing.</summary>
    /// <param name="packType">The packing word.</param>
    /// <param name="repeated">Whether the row is one repeated word instead of four literal words.</param>
    /// <returns>The scan line bytes, including any length prefix.</returns>
    private static byte[] WordRows(int packType, bool repeated)
    {
        byte[] words = [0x7C, 0x00, 0x03, 0xE0, 0x00, 0x1F, 0x7F, 0xFF];
        if (packType == 1)
        {
            return words;
        }

        return repeated ? [0x03, 0xFD, 0x7C, 0x00] : [0x09, 0x03, .. words];
    }

    /// <summary>Builds an eight-bit indexed PixMap with red, green and blue entries.</summary>
    /// <param name="rowBytes">The row bytes.</param>
    /// <param name="flags">The color table flags.</param>
    /// <param name="bounds">The raster bounds.</param>
    /// <param name="rows">The scan line bytes.</param>
    /// <returns>The specification.</returns>
    private static PictBitmapSpec IndexedSpec(int rowBytes, int flags, int[] bounds, byte[] rows) => new()
    {
        PixelMap = true,
        RowBytes = rowBytes,
        Bounds = bounds,
        PixelSize = EightBits,
        ComponentSize = EightBits,
        ColorTableFlags = flags,
        Palette = [[0, 0xFF, 0, 0], [1, 0, 0xFF, 0], [0x02, 0, 0, 0xFF]],
        Rows = rows,
    };

    /// <summary>Builds a direct PixMap.</summary>
    /// <param name="pixelSize">The pixel size.</param>
    /// <param name="componentSize">The component size.</param>
    /// <param name="components">The component count.</param>
    /// <param name="packType">The packing word.</param>
    /// <param name="rowBytes">The row bytes.</param>
    /// <param name="width">The raster width.</param>
    /// <returns>The specification.</returns>
    private static PictBitmapSpec DirectSpec(int pixelSize, int componentSize, int components, int packType, int rowBytes, int width) => new()
    {
        OperationCode = DirectBits,
        PixelMap = true,
        RowBytes = rowBytes,
        Bounds = [0, 0, 1, width],
        PixelType = DirectType,
        PixelSize = pixelSize,
        Components = components,
        ComponentSize = componentSize,
        PackType = packType,
    };
}
