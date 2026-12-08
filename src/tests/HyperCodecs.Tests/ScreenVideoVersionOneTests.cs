// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks Screen Video version 1 decoding on hand-built packets: block order, partial blocks, unchanged blocks, size changes and damaged data.</summary>
public sealed class ScreenVideoVersionOneTests
{
    /// <summary>The side of a block.</summary>
    private const int Side = 16;

    /// <summary>The side of a picture of two blocks by two blocks.</summary>
    private const int DoubleSide = 32;

    /// <summary>The bytes of one blue, green and red pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>The bytes of a block that is one block side across and high.</summary>
    private const int BlockBytes = Side * Side * PixelBytes;

    /// <summary>The bytes of a line of a block.</summary>
    private const int LineBytes = Side * PixelBytes;

    /// <summary>The width of a picture that is a block and a bit wide.</summary>
    private const int PartialWidth = 20;

    /// <summary>The height of a picture that is a block and a bit high.</summary>
    private const int PartialHeight = 18;

    /// <summary>The columns of the partial block at the right edge of the partial picture.</summary>
    private const int EdgeColumns = 4;

    /// <summary>The rows of the partial block at the top edge of the partial picture.</summary>
    private const int EdgeRows = 2;

    /// <summary>The first colour value.</summary>
    private const byte First = 0x11;

    /// <summary>The second colour value.</summary>
    private const byte Second = 0x22;

    /// <summary>The third colour value.</summary>
    private const byte Third = 0x33;

    /// <summary>The fourth colour value.</summary>
    private const byte Fourth = 0x44;

    /// <summary>The bytes cut from the end of a zlib stream to leave it unfinished.</summary>
    private const int CutBytes = 10;

    /// <summary>The bytes added past the end of a block's pixels.</summary>
    private const int ExtraBytes = 100;

    /// <summary>The last row of a picture a block high.</summary>
    private const int LastRow = Side - 1;

    /// <summary>The offset of the third byte of a pixel.</summary>
    private const int ThirdByte = 2;

    /// <summary>The offset of the first byte of the top line of a ramp block.</summary>
    private const int TopLineOffset = LastRow * LineBytes;

    /// <summary>Checks that blocks run from the bottom left along each row and then up.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FourBlocks_StartAtTheBottomLeftAndRunUp()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = ScreenVideoPackets.Join(
            ScreenVideoPackets.Header(Side, Side, DoubleSide, DoubleSide),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, First, First, First)),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, Second, Second, Second)),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, Third, Third, Third)),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, Fourth, Fourth, Fourth)));
        var frame = ScreenVideoDecoding.Decode(decoder, packet, true);
        await Assert.That(frame.Width).IsEqualTo(DoubleSide);
        await Assert.That(frame.Height).IsEqualTo(DoubleSide);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, DoubleSide, 0, DoubleSide - 1).Blue).IsEqualTo(First);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, DoubleSide, DoubleSide - 1, DoubleSide - 1).Blue).IsEqualTo(Second);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, DoubleSide, 0, 0).Blue).IsEqualTo(Third);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, DoubleSide, DoubleSide - 1, 0).Blue).IsEqualTo(Fourth);
    }

    /// <summary>Checks that the first line of a block's pixels is its bottom line and that bytes are blue, green, red.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockPixels_RunFromTheBottomLineUp()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = ScreenVideoPackets.Join(
            ScreenVideoPackets.Header(Side, Side, Side, Side),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Ramp(BlockBytes, 0)));
        _ = ScreenVideoDecoding.Decode(decoder, packet, true);
        ScreenVideoDecoding.BlueGreenRedPixel bottomLeftExpected = new(0, 1, ThirdByte);
        ScreenVideoDecoding.BlueGreenRedPixel topLeftExpected = new(unchecked((byte)TopLineOffset), unchecked((byte)(TopLineOffset + 1)), unchecked((byte)(TopLineOffset + ThirdByte)));
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, LastRow)).IsEqualTo(bottomLeftExpected);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(topLeftExpected);
    }

    /// <summary>Checks a picture that is not a whole number of blocks across or high, which has narrower blocks at the right edge and shorter ones at the top.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PartialBlocks_FillTheEdges()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = ScreenVideoPackets.Join(
            ScreenVideoPackets.Header(Side, Side, PartialWidth, PartialHeight),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, First, First, First)),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(EdgeColumns, Side, Second, Second, Second)),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, EdgeRows, Third, Third, Third)),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(EdgeColumns, EdgeRows, Fourth, Fourth, Fourth)));
        var frame = ScreenVideoDecoding.Decode(decoder, packet, true);
        await Assert.That(frame.Width).IsEqualTo(PartialWidth);
        await Assert.That(frame.Height).IsEqualTo(PartialHeight);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, PartialWidth, Side - 1, EdgeRows).Blue).IsEqualTo(First);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, PartialWidth, PartialWidth - 1, PartialHeight - 1).Blue).IsEqualTo(Second);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, PartialWidth, Side - 1, EdgeRows - 1).Blue).IsEqualTo(Third);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, PartialWidth, PartialWidth - 1, 0).Blue).IsEqualTo(Fourth);
    }

    /// <summary>Checks that an inter packet leaves a block without data as it was and replaces the others.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InterPacketBlockWithoutData_KeepsThePreviousPixels()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var key = ScreenVideoPackets.Join(
            ScreenVideoPackets.Header(Side, Side, DoubleSide, Side),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, First, First, First)),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, Second, Second, Second)));
        var inter = ScreenVideoPackets.Join(
            ScreenVideoPackets.Header(Side, Side, DoubleSide, Side),
            ScreenVideoPackets.Unchanged,
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, Third, Third, Third)));
        _ = ScreenVideoDecoding.Decode(decoder, key, true);
        _ = ScreenVideoDecoding.Decode(decoder, inter, false);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, DoubleSide, 0, 0).Blue).IsEqualTo(First);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, DoubleSide, DoubleSide - 1, 0).Blue).IsEqualTo(Third);
    }

    /// <summary>Checks that a key packet may change the picture size, and the decoder then gives pictures of the new size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_KeyPacketWithNewSize_GivesPicturesOfTheNewSize()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var small = ScreenVideoPackets.Join(
            ScreenVideoPackets.Header(Side, Side, Side, Side),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, First, First, First)));
        var large = ScreenVideoPackets.Join(
            ScreenVideoPackets.Header(DoubleSide, DoubleSide, DoubleSide, DoubleSide),
            ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(DoubleSide, DoubleSide, Second, Second, Second)));
        var first = ScreenVideoDecoding.Decode(decoder, small, true);
        var second = ScreenVideoDecoding.Decode(decoder, large, true);
        var third = ScreenVideoDecoding.Decode(decoder, small, true);
        await Assert.That(first.Width).IsEqualTo(Side);
        await Assert.That(second.Width).IsEqualTo(DoubleSide);
        await Assert.That(second.Y.Length).IsEqualTo(DoubleSide * DoubleSide);
        await Assert.That(third.Width).IsEqualTo(Side);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0).Blue).IsEqualTo(First);
    }

    /// <summary>Checks that an inter packet may not change the picture size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InterPacketWithNewPictureSize_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        _ = ScreenVideoDecoding.Decode(decoder, SolidPacket(Side, Side, Side, Side, First), true);
        var inter = SolidPacket(Side, Side, DoubleSide, Side, Second);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, inter, false)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an inter packet may not change the block size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InterPacketWithNewBlockSize_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        _ = ScreenVideoDecoding.Decode(decoder, SolidPacket(Side, Side, Side, Side, First), true);
        var inter = SolidPacket(DoubleSide, Side, Side, Side, Second);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, inter, false)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a stream cannot start with an inter packet, nor continue with one after a reset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InterPacketBeforeAKeyPacket_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = SolidPacket(Side, Side, Side, Side, First);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, false)).Throws<InvalidDataException>();
        _ = ScreenVideoDecoding.Decode(decoder, packet, true);
        _ = ScreenVideoDecoding.Decode(decoder, packet, false);
        decoder.Reset();
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, false)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that decoding resumes at a key packet after a reset, and starts from a black picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_KeyPacketAfterReset_StartsFromABlackPicture()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        _ = ScreenVideoDecoding.Decode(decoder, SolidPacket(Side, Side, Side, Side, First), true);
        decoder.Reset();
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, Side, Side), ScreenVideoPackets.Unchanged);
        var frame = ScreenVideoDecoding.Decode(decoder, packet, true);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0)).IsEqualTo(default(ScreenVideoDecoding.BlueGreenRedPixel));
        await Assert.That(Array.TrueForAll(frame.Y, static sample => sample == 0)).IsTrue();
    }

    /// <summary>Checks the packets that end too soon to hold their header, grid of blocks or a block.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedPacket_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var header = ScreenVideoPackets.Header(Side, Side, DoubleSide, DoubleSide);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, header[..(header.Length - 1)], true)).Throws<InvalidDataException>();
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, header, true)).Throws<InvalidDataException>();
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, [.. header, .. ScreenVideoPackets.Unchanged], true)).Throws<InvalidDataException>();
        var block = ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Side, Side, First, First, First));
        var oneBlock = ScreenVideoPackets.Header(Side, Side, Side, Side);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, [.. oneBlock, .. block[..(block.Length - 1)]], true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture with no width or no height is refused.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, Side)]
    [Arguments(Side, 0)]
    public async Task Decode_PictureWithNoPixels_ThrowsInvalidData(int width, int height)
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, width, height), ScreenVideoPackets.Unchanged);
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the zlib headers a block may not have.</summary>
    /// <param name="first">The first byte of the block.</param>
    /// <param name="second">The second byte of the block.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00, 0x00)]
    [Arguments(0x78, 0x00)]
    [Arguments(0x78, 0xBB)]
    public async Task Decode_BlockWithAnInvalidZlibHeader_ThrowsInvalidData(int first, int second)
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, Side, Side), ScreenVideoPackets.Block([(byte)first, (byte)second, 0x03, 0x00]));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a block that is one byte, too short for a zlib header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockShorterThanAZlibHeader_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, Side, Side), ScreenVideoPackets.Block([0x78]));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a block whose deflate data uses the reserved block type.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockWithAnInvalidDeflateStream_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, Side, Side), ScreenVideoPackets.Block([0x78, 0x01, 0x07, 0x00, 0x00]));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a block whose deflate data stops before its last block.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockWithATruncatedDeflateStream_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var compressed = ScreenVideoPackets.Compress(ScreenVideoPackets.Ramp(BlockBytes, 0));
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, Side, Side), ScreenVideoPackets.Block(compressed[..(compressed.Length - CutBytes)]));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a block that expands to more pixels than it has room for.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockWithTooManyPixels_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var pixels = new byte[BlockBytes + ExtraBytes];
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, Side, Side), ScreenVideoPackets.PixelBlock(pixels));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a block that expands to fewer pixels than it covers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockWithTooFewPixels_ThrowsInvalidData()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var pixels = new byte[BlockBytes - 1];
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, Side, Side), ScreenVideoPackets.PixelBlock(pixels));
        await Assert.That(() => ScreenVideoDecoding.Decode(decoder, packet, true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the Adler-32 trailer, which a block's deflate data does not need, is not checked.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockWithAWrongChecksum_StillDecodes()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var compressed = ScreenVideoPackets.Compress(ScreenVideoPackets.Solid(Side, Side, First, First, First));
        compressed[^1] ^= 0xFF;
        var packet = ScreenVideoPackets.Join(ScreenVideoPackets.Header(Side, Side, Side, Side), ScreenVideoPackets.Block(compressed));
        _ = ScreenVideoDecoding.Decode(decoder, packet, true);
        await Assert.That(ScreenVideoDecoding.PixelAt(decoder, Side, 0, 0).Blue).IsEqualTo(First);
    }

    /// <summary>Checks that a cancelled token stops decoding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CancelledToken_ThrowsOperationCanceled()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var packet = ScreenVideoDecoding.Packet(SolidPacket(Side, Side, Side, Side, First), true);
        await Assert.That(() => decoder.Decode(packet, [], source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks that the decoder refuses missing arguments.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MissingArguments_ThrowsArgumentNull()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = ScreenVideoDecoding.Packet(SolidPacket(Side, Side, Side, Side, First), true);
        await Assert.That(() => decoder.Decode(TestArguments.Null<MediaPacket>(), [])).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(packet, TestArguments.Null<List<VideoFrame>>())).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Flush(TestArguments.Null<List<VideoFrame>>())).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Recycle(TestArguments.Null<VideoFrame>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that a flush has nothing to give.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flush_AfterPictures_GivesNothing()
    {
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        _ = ScreenVideoDecoding.Decode(decoder, SolidPacket(Side, Side, Side, Side, First), true);
        List<VideoFrame> output = [];
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that a picture handed back is used again, that every sample is written again, and that pictures of another layout are not kept.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Recycle_Picture_IsReusedOnlyWhenItsLayoutMatches()
    {
        const int WideSampleBits = 16;
        using var decoder = ScreenVideoDecoding.Create(MediaCodec.ScreenVideo);
        var packet = SolidPacket(Side, Side, Side, Side, First);
        var first = ScreenVideoDecoding.Decode(decoder, packet, true);
        decoder.Recycle(first);
        decoder.Recycle(new(Side, Side, 0));
        decoder.Recycle(new(Side, Side, 0, 1, 0, VideoFrame.ByteSampleBits));
        decoder.Recycle(new(Side, Side, 0, 0, 1, VideoFrame.ByteSampleBits));
        decoder.Recycle(new(Side, Side, 0, 0, 0, WideSampleBits));
        var second = ScreenVideoDecoding.Decode(decoder, packet, true);
        await Assert.That(second).IsSameReferenceAs(first);
        decoder.Recycle(second);
        var third = ScreenVideoDecoding.Decode(decoder, SolidPacket(Side, Side, Side, Side, Second), true);
        await Assert.That(third).IsSameReferenceAs(first);
        await Assert.That(third.Y.Distinct().Count()).IsEqualTo(1);
    }

    /// <summary>Builds a key or inter packet whose blocks are all of one colour.</summary>
    /// <param name="blockWidth">The block width.</param>
    /// <param name="blockHeight">The block height.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="value">The value of every colour byte.</param>
    /// <returns>The packet.</returns>
    private static byte[] SolidPacket(int blockWidth, int blockHeight, int width, int height, byte value)
    {
        var blocks = new List<byte[]>();
        for (var bottom = 0; bottom < height; bottom += blockHeight)
        {
            for (var left = 0; left < width; left += blockWidth)
            {
                blocks.Add(ScreenVideoPackets.PixelBlock(ScreenVideoPackets.Solid(Math.Min(blockWidth, width - left), Math.Min(blockHeight, height - bottom), value, value, value)));
            }
        }

        return ScreenVideoPackets.Join(ScreenVideoPackets.Header(blockWidth, blockHeight, width, height), ScreenVideoPackets.Join([.. blocks]));
    }
}
