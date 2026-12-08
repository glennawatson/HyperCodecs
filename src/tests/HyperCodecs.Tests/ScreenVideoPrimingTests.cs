// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks Screen Video version 2 blocks whose zlib data is primed with the data of a key block.</summary>
public sealed class ScreenVideoPrimingTests
{
    /// <summary>The side of a block.</summary>
    private const int Side = 16;

    /// <summary>The side of a block that holds more than one chunk of priming bytes.</summary>
    private const int LargeSide = 64;

    /// <summary>The bytes of one blue, green and red pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>The bytes of a line of a small block.</summary>
    private const int LineBytes = Side * PixelBytes;

    /// <summary>The bytes of a small block.</summary>
    private const int BlockBytes = Side * LineBytes;

    /// <summary>The first line a test's diff block covers.</summary>
    private const int DifferenceStart = 4;

    /// <summary>The number of lines a test's diff block covers.</summary>
    private const int DifferenceLines = 8;

    /// <summary>The seed of the second key block's bytes.</summary>
    private const int SecondBlockSeed = 100;

    /// <summary>The grey of the default palette's second colour.</summary>
    private const byte DefaultPaletteGrey = 0x33;

    /// <summary>The offset of the green byte in a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The offset of the red byte in a pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>The last row of a picture a block high.</summary>
    private const int LastRow = Side - 1;

    /// <summary>The column outside every test's grid.</summary>
    private const byte OutsideGrid = 5;

    /// <summary>Checks a block that changes some lines and is primed with the key block at its own position: it copies the first lines of the key block into later lines.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DifferenceBlockPrimedWithTheKeyBlock_CopiesFromTheKeyData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var pixels = ScreenVideoPackets.Pattern(BlockBytes);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Side, KeyBlock(pixels)), true);

        // The copy starts at the first byte of the primer, which is a whole block before the first byte of this block's data.
        var data = new FixedDeflateWriter().Copy(DifferenceLines * LineBytes, BlockBytes).ToArray();
        var inter = ScreenVideoPackets.BlockVersionTwo((byte)(ScreenVideoPackets.PrimePrevious | ScreenVideoPackets.Difference), [DifferenceStart, DifferenceLines], data);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Side, inter), false);
        var expected = ScreenVideoDecoding.TopLineFirst(pixels, Side);
        for (var line = 0; line < DifferenceLines; line++)
        {
            pixels.AsSpan(line * LineBytes, LineBytes).CopyTo(expected.AsSpan((LastRow - DifferenceStart - line) * LineBytes));
        }

        await Assert.That(decoder.Pixels.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks a whole block primed with the key block at its own position.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockPrimedWithTheKeyBlock_GivesTheCopiedPixels()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var pixels = ScreenVideoPackets.Pattern(BlockBytes);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Side, KeyBlock(pixels)), true);
        var data = new FixedDeflateWriter().Copy(BlockBytes, BlockBytes).ToArray();
        var inter = ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.PrimePrevious, [], data);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Side, inter), false);
        await Assert.That(decoder.Pixels.SequenceEqual(ScreenVideoDecoding.TopLineFirst(pixels, Side))).IsTrue();
    }

    /// <summary>Checks a block primed with a key block that another block of the grid holds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockPrimedWithAnotherKeyBlock_GivesThatBlocksPixels()
    {
        const int Width = 2 * Side;
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var left = ScreenVideoPackets.Pattern(BlockBytes);
        var right = ScreenVideoPackets.Ramp(BlockBytes, SecondBlockSeed);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Width, KeyBlock(left), KeyBlock(right)), true);

        // The explicit position is the right block: column 1 of row 0.
        var data = new FixedDeflateWriter().Copy(BlockBytes, BlockBytes).ToArray();
        var inter = ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.PrimeCurrent, [1, 0], data);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Width, inter, ScreenVideoPackets.Unchanged), false);
        ScreenVideoDecoding.BlueGreenRedPixel expected = new(SecondBlockSeed, SecondBlockSeed + GreenOffset, SecondBlockSeed + RedOffset);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Width, 0, LastRow)).IsEqualTo(expected);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Width, Side, LastRow)).IsEqualTo(expected);
    }

    /// <summary>Checks priming data longer than one chunk, which the decoder feeds to the inflater in pieces.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockPrimedWithManyChunks_GivesTheCopiedPixels()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var pixels = ScreenVideoPackets.Pattern(LargeSide * LargeSide * PixelBytes);
        _ = ScreenVideoDecoding.Decode(decoder, LargePacket(KeyBlock(pixels)), true);
        var data = new FixedDeflateWriter().Copy(pixels.Length, pixels.Length).ToArray();
        _ = ScreenVideoDecoding.Decode(decoder, LargePacket(ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.PrimePrevious, [], data)), false);
        await Assert.That(decoder.Pixels.SequenceEqual(ScreenVideoDecoding.TopLineFirst(pixels, LargeSide))).IsTrue();
    }

    /// <summary>Checks a hybrid block primed with the hybrid data of its key block.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HybridBlockPrimedWithTheKeyBlock_GivesTheCopiedPixels()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        var indices = new byte[Side * Side];
        indices.AsSpan().Fill(1);
        var key = ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.Hybrid, [], ScreenVideoPackets.Compress(indices));
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Side, key), true);
        var data = new FixedDeflateWriter().Copy(indices.Length, indices.Length).ToArray();
        var inter = ScreenVideoPackets.BlockVersionTwo((byte)(ScreenVideoPackets.Hybrid | ScreenVideoPackets.PrimePrevious), [], data);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Side, inter), false);
        ScreenVideoDecoding.BlueGreenRedPixel expected = new(DefaultPaletteGrey, DefaultPaletteGrey, DefaultPaletteGrey);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(expected);
    }

    /// <summary>Checks a primed block whose key block had no data, so there is nothing to prime with.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockPrimedWithAKeyBlockThatHadNoData_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Side, ScreenVideoPackets.Unchanged), true);
        var data = new FixedDeflateWriter().Literal(0).ToArray();
        var inter = ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.PrimePrevious, [], data);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, Packet(Side, inter), false)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a primed block that names a block outside the grid.</summary>
    /// <param name="column">The column of the priming block.</param>
    /// <param name="row">The row of the priming block.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(OutsideGrid, 0)]
    [Arguments(0, OutsideGrid)]
    public async Task Decode_BlockPrimedOutsideTheGrid_ThrowsInvalidData(int column, int row)
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo2);
        _ = ScreenVideoDecoding.Decode(decoder, Packet(Side, KeyBlock(ScreenVideoPackets.Pattern(BlockBytes))), true);
        var inter = ScreenVideoPackets.BlockVersionTwo(ScreenVideoPackets.PrimeCurrent, [(byte)column, (byte)row], new FixedDeflateWriter().Literal(0).ToArray());
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, Packet(Side, inter), false)).Throws<InvalidDataException>();
    }

    /// <summary>Makes a key block of 24-bit colour.</summary>
    /// <param name="pixels">The pixels, bottom line first.</param>
    /// <returns>The block.</returns>
    private static byte[] KeyBlock(byte[] pixels) => ScreenVideoPackets.BlockVersionTwo(0, [], ScreenVideoPackets.Compress(pixels));

    /// <summary>Builds a packet of blocks one block high, with no header flags.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The packet.</returns>
    private static byte[] Packet(int width, params byte[][] blocks) =>
        ScreenVideoPackets.Join(ScreenVideoPackets.HeaderVersionTwo(Side, Side, width, Side, 0), ScreenVideoPackets.Join(blocks));

    /// <summary>Builds a packet of one large block.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The packet.</returns>
    private static byte[] LargePacket(byte[] block) =>
        ScreenVideoPackets.Join(ScreenVideoPackets.HeaderVersionTwo(LargeSide, LargeSide, LargeSide, LargeSide, 0), block);
}
