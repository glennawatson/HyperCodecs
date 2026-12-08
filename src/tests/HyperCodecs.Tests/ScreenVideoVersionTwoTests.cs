// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks Screen Video version 2 decoding on hand-built packets: hybrid colour, palettes, blocks that change some lines, second sets of blocks and damaged data.</summary>
public sealed class ScreenVideoVersionTwoTests
{
    /// <summary>The side of a block.</summary>
    private const int Side = 16;

    /// <summary>The side of a picture of two blocks by two blocks.</summary>
    private const int DoubleSide = 32;

    /// <summary>The bytes of one blue, green and red pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>The bytes of a block that is one block side across and high.</summary>
    private const int BlockBytes = Side * Side * PixelBytes;

    /// <summary>The pixels of a block.</summary>
    private const int BlockPixels = Side * Side;

    /// <summary>The last row of a picture a block high.</summary>
    private const int LastRow = Side - 1;

    /// <summary>The first colour value.</summary>
    private const byte First = 0x11;

    /// <summary>The second colour value.</summary>
    private const byte Second = 0x22;

    /// <summary>The third colour value.</summary>
    private const byte Third = 0x33;

    /// <summary>The bytes of an expanded palette block.</summary>
    private const int PaletteBytes = 384;

    /// <summary>The palette index that tests give a new colour.</summary>
    private const int ChangedIndex = 5;

    /// <summary>The first line a test's diff block covers.</summary>
    private const int DifferenceStart = 2;

    /// <summary>The number of lines a test's diff block covers.</summary>
    private const int DifferenceLines = 3;

    /// <summary>The offset of the green byte in a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The offset of the red byte in a pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>The pixels the hybrid test sets before its black ones.</summary>
    private const int FivePixels = 5;

    /// <summary>The column of the white 15-bit colour in the hybrid test.</summary>
    private const int WhiteColumn = 2;

    /// <summary>The column of the 15-bit colour with each channel at one.</summary>
    private const int WidenedColumn = 3;

    /// <summary>The column of the last palette colour in the hybrid test.</summary>
    private const int LastPaletteColumn = 4;

    /// <summary>The first black column in the hybrid test.</summary>
    private const int BlackColumn = 5;

    /// <summary>The stream palette's green byte for the changed colour.</summary>
    private const byte PaletteGreen = 2;

    /// <summary>The flag byte of a block with 24-bit colour and nothing else.</summary>
    private const byte TrueColor = 0;

    /// <summary>Checks that a version 2 block of 24-bit colour reads like a version 1 block.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TrueColorKeyBlock_PlacesTheLinesFromTheBottomUp()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var pixels = ScreenVideoPackets.Pattern(BlockBytes);
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(ScreenVideoPackets.BlockVersionTwo(TrueColor, [], ScreenVideoPackets.Compress(pixels))), true);
        await Assert.That(decoder.Pixels.SequenceEqual(ScreenVideoDecoding.TopLineFirst(pixels, Side))).IsTrue();
    }

    /// <summary>Checks that hybrid pixels read as palette indices from the default palette and as 15-bit colours widened to eight bits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HybridBlock_ReadsIndicesAndFifteenBitColors()
    {
        const int WidenedOne = 8;
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        byte[] data = [0x01, 0xFC, 0x00, 0xFF, 0xFF, 0x84, 0x21, 0x7F, .. new byte[BlockPixels - FivePixels]];
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.Hybrid, [], ScreenVideoPackets.Compress(data))), true);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow)).IsEqualTo(Grey(Third));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 1, LastRow)).IsEqualTo(Pixel(0, 0, byte.MaxValue));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, WhiteColumn, LastRow)).IsEqualTo(Grey(byte.MaxValue));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, WidenedColumn, LastRow)).IsEqualTo(Grey(WidenedOne));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, LastPaletteColumn, LastRow)).IsEqualTo(Grey(0xEE));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, BlackColumn, LastRow)).IsEqualTo(Grey(0));
    }

    /// <summary>Checks the hybrid data that ends before the block's last pixel or inside a 15-bit colour.</summary>
    /// <param name="length">The bytes of hybrid data.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(BlockPixels - 1)]
    public async Task Decode_HybridBlockWithTooFewPixels_ThrowsInvalidData(int length)
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var packet = KeyPacket(ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.Hybrid, [], ScreenVideoPackets.Compress(new byte[length])));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks hybrid data whose last byte starts a 15-bit colour that is not finished.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HybridBlockEndingInsideAColor_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        byte[] data = [.. new byte[BlockPixels - 1], 0x80];
        var packet = KeyPacket(ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.Hybrid, [], ScreenVideoPackets.Compress(data)));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a stream palette replaces the default, stays for later packets, and goes at a reset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_StreamPalette_ReplacesTheDefaultUntilReset()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var palette = new byte[PaletteBytes];
        palette[(ChangedIndex * PixelBytes)] = 1;
        palette[(ChangedIndex * PixelBytes) + GreenOffset] = PaletteGreen;
        palette[(ChangedIndex * PixelBytes) + RedOffset] = Third;
        var hybridBlock = ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.Hybrid, [], ScreenVideoPackets.Compress([.. Enumerable.Repeat((byte)ChangedIndex, BlockPixels)]));
        var withPalette = ScreenVideoPackets.Join(
            ScreenVideoPackets.HeaderVersionTwo(Side, Side, Side, Side, ScreenVideoPackets.HasPalette),
            ScreenVideoPackets.Block(ScreenVideoPackets.Compress(palette)),
            hybridBlock);
        var withoutPalette = KeyPacket(hybridBlock);
        _ = ScreenVideoDecoding.Decode(decoder, withPalette, true);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(Pixel(1, PaletteGreen, Third));
        _ = ScreenVideoDecoding.Decode(decoder, withoutPalette, false);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(Pixel(1, PaletteGreen, Third));
        decoder.Reset();
        _ = ScreenVideoDecoding.Decode(decoder, withoutPalette, true);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(Grey(byte.MaxValue));
    }

    /// <summary>Checks the palette blocks that are not a whole palette, or not a block at all.</summary>
    /// <param name="length">The bytes the palette block expands to.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PaletteBytes - 1)]
    [Arguments(PaletteBytes + 1)]
    public async Task Decode_PaletteBlockOfTheWrongSize_ThrowsInvalidData(int length)
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var packet = ScreenVideoPackets.Join(
            ScreenVideoPackets.HeaderVersionTwo(Side, Side, Side, Side, ScreenVideoPackets.HasPalette),
            ScreenVideoPackets.Block(ScreenVideoPackets.Compress(new byte[length])),
            ScreenVideoPackets.Unchanged);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a palette block with no data at all.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_EmptyPaletteBlock_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var packet = ScreenVideoPackets.Join(
            ScreenVideoPackets.HeaderVersionTwo(Side, Side, Side, Side, ScreenVideoPackets.HasPalette),
            ScreenVideoPackets.Unchanged,
            ScreenVideoPackets.Unchanged);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a block that changes some lines is built on the key picture, not on the picture before it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DifferenceBlock_ChangesOnlyItsLinesOfTheKeyPicture()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(TrueColorBlock(First)), true);
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(TrueColorBlock(Second)), false);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(Grey(Second));
        var diff = ScreenVideoPackets.BlockVersionTwo(
            ScreenVideoPackets.Difference,
            [DifferenceStart, DifferenceLines],
            ScreenVideoPackets.Compress(ScreenVideoPackets.Solid(Side, DifferenceLines, Third, Third, Third)));
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(diff), false);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow - 1)).IsEqualTo(Grey(First));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow - DifferenceStart)).IsEqualTo(Grey(Third));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, Side - 1, LastRow - DifferenceStart - DifferenceLines + 1)).IsEqualTo(Grey(Third));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow - DifferenceStart - DifferenceLines)).IsEqualTo(Grey(First));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(Grey(First));
    }

    /// <summary>Checks that a diff block that covers no lines restores the block from the key picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DifferenceBlockWithNoLines_RestoresTheKeyPicture()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(TrueColorBlock(First)), true);
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(TrueColorBlock(Second)), false);
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.Difference, [0, 0], [])), false);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(Grey(First));
    }

    /// <summary>Checks a diff block whose lines run past the block, and one that ends before its position bytes.</summary>
    /// <param name="start">The first line.</param>
    /// <param name="lines">The number of lines.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Side, 1)]
    [Arguments(0, Side + 1)]
    [Arguments(Side - 1, 2)]
    public async Task Decode_DifferenceBlockPastTheBlock_ThrowsInvalidData(int start, int lines)
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(TrueColorBlock(First)), true);
        var packet = KeyPacket(ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.Difference, [(byte)start, (byte)lines], []));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, false)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a diff block with no key picture before it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DifferenceBlockBeforeAnyKeyPicture_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var packet = KeyPacket(ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.Difference, [0, 1], ScreenVideoPackets.Compress(new byte[PixelBytes * Side])));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the blocks whose format byte gives a colour depth other than 24-bit and hybrid, or whose header fields end too soon.</summary>
    /// <param name="flags">The format byte.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x08)]
    [Arguments(0x18)]
    [Arguments(0x04)]
    [Arguments(0x02)]
    public async Task Decode_BlockWithAnInvalidFormat_ThrowsInvalidData(int flags)
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var packet = KeyPacket(ScreenVideoPackets.Block([(byte)flags]));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a block with a format byte and no zlib data is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockWithNoZlibData_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var packet = KeyPacket(ScreenVideoPackets.BlockVersionTwo(TrueColor, [], []));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a second set of blocks is applied over the key picture, and that the key picture itself is kept without it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SecondSetOfBlocks_ChangesTheShownPictureButNotTheKeyPicture()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var diff = ScreenVideoPackets.BlockVersionTwo(
            ScreenVideoPackets.Difference,
            [DifferenceStart, DifferenceLines],
            ScreenVideoPackets.Compress(ScreenVideoPackets.Solid(Side, DifferenceLines, Third, Third, Third)));
        var key = ScreenVideoPackets.Join(
            ScreenVideoPackets.HeaderVersionTwo(Side, Side, Side, Side, ScreenVideoPackets.HasIntraFrame),
            TrueColorBlock(First),
            diff);
        _ = ScreenVideoDecoding.Decode(decoder, key, true);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow - DifferenceStart)).IsEqualTo(Grey(Third));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow)).IsEqualTo(Grey(First));
        var inter = ScreenVideoPackets.BlockVersionTwo(
            ScreenVideoPackets.Difference,
            [0, 1],
            ScreenVideoPackets.Compress(ScreenVideoPackets.Solid(Side, 1, Second, Second, Second)));
        _ = ScreenVideoDecoding.Decode(decoder, KeyPacket(inter), false);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow)).IsEqualTo(Grey(Second));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow - DifferenceStart)).IsEqualTo(Grey(First));
    }

    /// <summary>Checks a second set of blocks with an unchanged block, and a packet that ends before its second set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SecondSetOfBlocks_MayLeaveBlocksUnchangedButMustBePresent()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var header = ScreenVideoPackets.HeaderVersionTwo(Side, Side, Side, Side, ScreenVideoPackets.HasIntraFrame);
        var complete = ScreenVideoPackets.Join(header, TrueColorBlock(First), ScreenVideoPackets.Unchanged);
        _ = ScreenVideoDecoding.Decode(decoder, complete, true);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(Grey(First));
        var missing = ScreenVideoPackets.Join(header, TrueColorBlock(First), [0]);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, missing, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that key pictures of another size, and of the same size again, decode with the block data of each.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_KeyPicturesOfDifferentSizes_EachBuildTheirOwnState()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var large = ScreenVideoPackets.Join(
            ScreenVideoPackets.HeaderVersionTwo(DoubleSide, DoubleSide, DoubleSide, DoubleSide, 0),
            ScreenVideoPackets.BlockVersionTwo(TrueColor, [], ScreenVideoPackets.Compress(ScreenVideoPackets.Solid(DoubleSide, DoubleSide, Second, Second, Second))));
        var first = ScreenVideoDecoding.Decode(decoder, KeyPacket(TrueColorBlock(First)), true);
        var second = ScreenVideoDecoding.Decode(decoder, large, true);
        var third = ScreenVideoDecoding.Decode(decoder, KeyPacket(TrueColorBlock(Third)), true);
        var fourth = ScreenVideoDecoding.Decode(decoder, KeyPacket(TrueColorBlock(First)), true);
        await Assert.That(first.Width).IsEqualTo(Side);
        await Assert.That(second.Width).IsEqualTo(DoubleSide);
        await Assert.That(third.Width).IsEqualTo(Side);
        await Assert.That(fourth.Width).IsEqualTo(Side);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(Grey(First));
    }

    /// <summary>Makes a grey pixel.</summary>
    /// <param name="value">The value of all three bytes.</param>
    /// <returns>The pixel.</returns>
    private static ScreenVideoDecoding.BlueGreenRedPixel Grey(byte value) => new(value, value, value);

    /// <summary>Makes a pixel.</summary>
    /// <param name="blue">The blue byte.</param>
    /// <param name="green">The green byte.</param>
    /// <param name="red">The red byte.</param>
    /// <returns>The pixel.</returns>
    private static ScreenVideoDecoding.BlueGreenRedPixel Pixel(byte blue, byte green, byte red) => new(blue, green, red);

    /// <summary>Makes a block of 24-bit colour that is all one grey.</summary>
    /// <param name="value">The value of every colour byte.</param>
    /// <returns>The block.</returns>
    private static byte[] TrueColorBlock(byte value) =>
        ScreenVideoPackets.BlockVersionTwo(TrueColor, [], ScreenVideoPackets.Compress(ScreenVideoPackets.Solid(Side, Side, value, value, value)));

    /// <summary>Builds a packet of one block and no flags.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The packet.</returns>
    private static byte[] KeyPacket(byte[] block) => ScreenVideoPackets.Join(ScreenVideoPackets.HeaderVersionTwo(Side, Side, Side, Side, 0), block);
}
