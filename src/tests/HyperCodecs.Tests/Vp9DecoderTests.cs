// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Checks managed VP9 output against independently encoded synthetic planes.</summary>
public sealed class Vp9DecoderTests
{
    /// <summary>The side of the smallest square fixture.</summary>
    private const int Side = Vp9DecoderFixtures.RedSide;

    /// <summary>The odd fixture width in samples.</summary>
    private const int OddWidth = 15;

    /// <summary>The sample precision that no VP9 picture here uses.</summary>
    private const int TenBits = 10;

    /// <summary>The odd fixture height in samples.</summary>
    private const int OddHeight = 13;

    /// <summary>The same color with odd width and height, encoded without resizing.</summary>
    private const string OddRed = "824983420000E000C60038241C1800000020000010BFFFFFC8D78031FFFFFFECFC870FFFFFFF6C8C0000";

    /// <summary>The checksum of the decoded synthetic luma and chroma ramps in raster order.</summary>
    private const string GradientHash = "76DD9BE2EFDDFDECB31F59F4A423793FEE7042249EC9AD17A3229F63AD5CFC37";

    /// <summary>The same input geometry with 4:2:2 sampling, encoded by libvpx.</summary>
    private const string ProfileOne422 =
        "A24983420800200018C0070483830000000400007D106C7FFFFFF0711FD1B2FFFD4BFB3FFFD23BCD427E23E2BEAF19FFFFFFFDFF3B8AC877FFFA4BFE3BFFFFF0"
        + "FE3FA4C7FFCF5FFFFFFF6A81A7E223FF59FFF4B7FFCD6F1263F18EC7FFA4779A84FC47FFD23BCD427E05AFFF910EC1CFF70FFFFEBA5FA7AFFF307ED72DA5BD65"
        + "9FB1A29FFFFFC3F8FE931FFF3D7FFE991FFFFCD6F1263F39FF4988CDD4FE990537E0220FFF69019E80";

    /// <summary>The same input geometry with 4:4:0 sampling, encoded by libvpx.</summary>
    private const string ProfileOne440 =
        "A24983420400200018C0070483830000000400007AEBBBFFFFFF827CC84097FFEA5FD9FFFE91DE6A13F11F15F578CFFFFFFFF10604D3C33FFFD25FF1DFFF910E"
        + "C1CFF8EFFFFFFFB262CB2A17FF59FFF4B7FFF5D2FD3D7FF98D27FD23BCD427E23FFE91DE6A13F02D7FFC88760E7FC77FFE443B073FE3BFFFD74BF4F5FFE96FFF"
        + "EBA5FA7AFFF46FAFAFBAA78D47F63453FFFFD7380B3B0A4FFFB145EF9CE1993770829BF01107FFB480CF40";

    /// <summary>Checks independently decoded planes and reuse for each profile 1 YCbCr layout.</summary>
    /// <param name="packetHex">The libvpx keyframe without IVF framing.</param>
    /// <param name="chromaWidth">The width of each decoded chroma plane.</param>
    /// <param name="chromaHeight">The height of each decoded chroma plane.</param>
    /// <param name="expectedHash">The SHA-256 of all planes decoded by FFmpeg.</param>
    /// <param name="token">Cancels reconstruction and display.</param>
    /// <returns>A task tracking independent pixel and buffer checks.</returns>
    [Test]
    [Arguments(Vp9DecoderFixtures.ProfileOne444, 17, 13, "0FE2B1534C4D8C8893DEA0253175747EAA499E9021F6C71692027D07BF03D666")]
    [Arguments(ProfileOne422, 9, 13, "641BA58F1075B0E525D7D70F1EE3B2BC1F137C3DAD2EC37D801E8DB2272B4373")]
    [Arguments(ProfileOne440, 17, 7, "18B2345108654B483D60A5B80F39ED9C669CFDED02329F1828A7DE975AFC8F43")]
    public async Task Decode_ProfileOne_MatchesIndependentPlanes(string packetHex, int chromaWidth, int chromaHeight, string expectedHash, CancellationToken token)
    {
        const byte DisplayFirstSlot = 0xA8;
        using var decoder = Open(Side, Side);
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(Convert.FromHexString(packetHex), 0), frames, token);
        var first = frames.Single();
        await Assert.That(first.ChromaWidth).IsEqualTo(chromaWidth);
        await Assert.That(first.ChromaHeight).IsEqualTo(chromaHeight);
        await Assert.That(PlaneHash(first)).IsEqualTo(expectedHash);

        decoder.Recycle(first);
        frames.Clear();
        decoder.Decode(Packet([DisplayFirstSlot], 1), frames, token);
        var repeat = frames.Single();
        await Assert.That(ReferenceEquals(first, repeat)).IsTrue();
        await Assert.That(PlaneHash(repeat)).IsEqualTo(expectedHash);
    }

    /// <summary>Rejects profile 1 color flags that are invalid or not representable by YCbCr planes.</summary>
    /// <param name="color">The first byte of the profile 1 colour configuration.</param>
    /// <param name="redGreenBlue">Whether the colour space represents RGB instead of invalid YCbCr.</param>
    /// <returns>A task tracking the expected failure.</returns>
    [Test]
    [Arguments((byte)0x0C, false)]
    [Arguments((byte)0x02, false)]
    [Arguments((byte)0xE0, true)]
    public async Task Read_ProfileOne_RejectsInvalidOrRedGreenBlueColor(byte color, bool redGreenBlue)
    {
        var packet = Convert.FromHexString(Vp9DecoderFixtures.ProfileOne444);
        packet[sizeof(uint)] = color;
        if (redGreenBlue)
        {
            await Assert.That(() => Vp9HeaderReader.Read(packet)).Throws<NotSupportedException>();
            return;
        }

        await Assert.That(() => Vp9HeaderReader.Read(packet)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that every picture of a libvpx lossless clip with partitions cut by the image edge matches FFmpeg sample for sample.</summary>
    /// <param name="name">The fixture and hash list name, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vp9-lossless-partitions")]
    public Task Decode_LosslessClip_MatchesTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name, ".webm");

    /// <summary>Checks all three planes, including coded bounds that do not align to a mode-info cell.</summary>
    /// <param name="packetHex">The independent encoder's packet in hex.</param>
    /// <param name="width">The coded width.</param>
    /// <param name="height">The coded height.</param>
    /// <returns>A task tracking the assertions.</returns>
    [Test]
    [Arguments(Vp9DecoderFixtures.Red, Side, Side)]
    [Arguments(OddRed, OddWidth, OddHeight)]
    [Arguments(Vp9DecoderFixtures.TiledRed, Vp9DecoderFixtures.TileWidth, Vp9DecoderFixtures.TileHeight)]
    public async Task Decode_ConstantColor_ReconstructsAllPlanes(string packetHex, int width, int height)
    {
        const byte Luma = 81;
        const byte ChromaBlue = 90;
        const byte ChromaRed = 240;
        using var decoder = Open(width, height);
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(Convert.FromHexString(packetHex), 0), frames);
        var frame = frames.Single();
        await Assert.That(frame.Width).IsEqualTo(width);
        await Assert.That(frame.Height).IsEqualTo(height);
        await Assert.That(frame.Y.AsSpan().IndexOfAnyExcept(Luma)).IsEqualTo(-1);
        await Assert.That(frame.U.AsSpan().IndexOfAnyExcept(ChromaBlue)).IsEqualTo(-1);
        await Assert.That(frame.V.AsSpan().IndexOfAnyExcept(ChromaRed)).IsEqualTo(-1);
    }

    /// <summary>Checks entropy decoding and spatial reconstruction across nonuniform planes.</summary>
    /// <returns>A task tracking the assertion.</returns>
    [Test]
    public async Task Decode_SyntheticGradients_MatchesIndependentPlanes()
    {
        const string Gradient =
            "824983420000F000F60038241C1800000020000079F90FFFFFFC257E417F"
            + "7B9547FFFFEFD9FFFFFF2183FF1A74347C1D9F6DFE90FBFBAE65F9A39E83"
            + "7E998D2EFC76378E8B61FFD48C7E10E608E595D9DF7C190D4FFB847B0B91"
            + "E93F71369F945C82FF8507E7FDC62FFFFFDFB3E50B0FFFFFB2D4AF8F2A15"
            + "FFFFF1A17FFFEFB0FFFFFFF296DCCED75433FFFFE342FFFFE6F521E9DFFF"
            + "FE9AEAFD08C52FFFFFF2183FFFAE78D3BD66B7F412DEBFFC15EE9C4FD13D"
            + "0C59ADFBEB7727F64CCC1DF27F1C2FE722DC9BD13581F35AA5037FF15BFA"
            + "277FFFFC09B79F332F7FFFF7ACFFFFFF0213EB8FB9FFFFEFB0FFFFFF257F"
            + "F49DDE7FFFF9BBC76DFFFFD98D7D33FA2D2B375CC0FD39D2F9847DD17A63"
            + "FF5E3BFFA005FDEA6FCE677F75CC0DF93F9AFA6634BD1AE04EA0FFFFEE96"
            + "515FFC39A7FAB57FFFFEF5D5ACE1A6EF3BBBFF65338B8FC210BC99B06919"
            + "080571FE1E007DC10301FEFFFFFF34F88925BFFFFC5A3FFFFF34F88925BF"
            + "FFFC57A883FFFE2FE257F164D1C23D69DE06C039EE2FFFF8DCEF09E8A2FF"
            + "6FD13A06BBBB1EFAF7D06FF3EB825BF14F51DB489FD5F22BE181F60EEE81"
            + "AE00E2EAB2952B9E3FC9A7FF524B905FDEE551FFFFFBF67FFFFFC860FFFF"
            + "F71B3F3D4FD4B2EF1DF7FF4C9BE237FA84BEF90159B7FFB23FFFF61E4BFF"
            + "F93AC42BF57E3B5BD7FF257AD7DEF33B7B7FE3EF527E36BB14F23C";
        using var decoder = Open(Side, Side);
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(Convert.FromHexString(Gradient), 0), frames);
        await Assert.That(PlaneHash(frames.Single())).IsEqualTo(GradientHash);
    }

    /// <summary>Checks split blocks and updated probability models against an independent 32x32 keyframe.</summary>
    /// <returns>A task tracking the reference-plane comparison.</returns>
    [Test]
    public async Task Decode_TexturedKeyframe_MatchesIndependentPlanes()
    {
        const string Expected = "7033DB8EB6EE4E10849C67B9D9E37C17FA19D46CB5266BA7CF7CD3ECECB02B3F";
        using var decoder = Open(Vp9DecoderFixtures.TexturedSide, Vp9DecoderFixtures.TexturedSide);
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(Convert.FromHexString(Vp9DecoderFixtures.Textured), 0), frames);
        await Assert.That(PlaneHash(frames.Single())).IsEqualTo(Expected);
    }

    /// <summary>Checks a terminal subexponential update near the end of the inverse probability map.</summary>
    /// <returns>A task tracking the updated model assertion.</returns>
    [Test]
    public async Task ReadCompressedHeader_LargeDelta_RemapMatchesSectionSix()
    {
        const string Model =
            "7D8FD8FD57B1E9E7BDE2348BD67A6F7FE68AF77B483D57BBB79433A0FD8F"
            + "D8EF288363FD1DC51351C1B9A39D8AE728CDD80000";
        const int CoefficientProbability = 47;
        const byte ExpectedProbability = 4;
        Span<byte> coefficients = stackalloc byte[Vp9ProbabilityHeader.Coefficients];
        Span<byte> skips = stackalloc byte[Vp9ProbabilityHeader.Skips];
        Vp9ProbabilityHeader.Read(Convert.FromHexString(Model), coefficients, skips);
        var actual = coefficients[CoefficientProbability];
        await Assert.That(actual).IsEqualTo(ExpectedProbability);
    }

    /// <summary>Checks reference display from a superframe and its invalidation on seek.</summary>
    /// <returns>A task tracking decoder output and rejection.</returns>
    [Test]
    public async Task Decode_Superframe_ProcessesReferenceDisplayInOrder()
    {
        const byte DisplayLastSlot = 0x8F;
        const byte IndexMarker = 0xC1;
        const int PacketTime = 3;
        var key = Convert.FromHexString(Vp9DecoderFixtures.Red);
        byte[] indexed = [.. key, DisplayLastSlot, IndexMarker, (byte)key.Length, 1, IndexMarker];
        using var decoder = Open(Side, Side);
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(indexed, PacketTime), frames);
        var first = frames[0];
        var repeat = frames[1];
        await Assert.That(repeat.Time).IsEqualTo(PacketTime);
        await Assert.That(repeat.Y.AsSpan().SequenceEqual(first.Y)).IsTrue();
        await Assert.That(repeat.U.AsSpan().SequenceEqual(first.U)).IsTrue();
        await Assert.That(repeat.V.AsSpan().SequenceEqual(first.V)).IsTrue();
        decoder.Reset();
        await Assert.That(() => decoder.Decode(Packet([DisplayLastSlot], 0), frames)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an invalid later subframe never exposes an earlier new picture from the same packet.</summary>
    /// <returns>A task tracking the rejection and rollback assertions.</returns>
    [Test]
    public async Task Decode_InvalidSecondSubframe_RollsBackThePacket()
    {
        const byte DisplayFirstSlot = 0x88;
        const byte IndexMarker = 0xC1;
        var key = Convert.FromHexString(Vp9DecoderFixtures.Red);
        byte[] indexed = [.. key, 0, IndexMarker, (byte)key.Length, 1, IndexMarker];
        using var decoder = Open(Side, Side);
        List<VideoFrame> frames = [];
        await Assert.That(() => decoder.Decode(Packet(indexed, 0), frames)).Throws<InvalidDataException>();
        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(() => decoder.Decode(Packet([DisplayFirstSlot], 0), frames)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that cancellation occurs before interpreting the packet's bytes.</summary>
    /// <returns>A task tracking the cancellation assertion.</returns>
    [Test]
    public async Task Decode_PreCancelled_LeavesOutputUnchanged()
    {
        using var decoder = Open(Side, Side);
        var cancelled = new CancellationToken(true);
        List<VideoFrame> frames = [];
        await Assert.That(() => decoder.Decode(new(), frames, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(frames.Count).IsEqualTo(0);
    }

    /// <summary>Checks that output still recycles when the coded size changes from the track size.</summary>
    /// <returns>A task tracking the reuse assertion.</returns>
    [Test]
    public async Task Decode_ChangedCodedSize_ReusesDisplayBuffer()
    {
        using var decoder = Open(Side, Side);
        var packet = Packet(Convert.FromHexString(OddRed), 0);
        List<VideoFrame> frames = [];
        decoder.Decode(packet, frames);
        var first = frames.Single();
        decoder.Recycle(first);
        frames.Clear();
        decoder.Decode(packet, frames);
        await Assert.That(ReferenceEquals(first, frames.Single())).IsTrue();
    }

    /// <summary>Checks that flushing never produces pictures and that a null output list is refused.</summary>
    /// <returns>A task tracking the assertions.</returns>
    [Test]
    public async Task Flush_AnyState_AddsNothing()
    {
        using var decoder = Open(Side, Side);
        List<VideoFrame> frames = [];
        decoder.Flush(frames);
        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(() => decoder.Flush(TestArguments.Null<List<VideoFrame>>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that a keyframe that is not shown gives no picture until a later packet displays it.</summary>
    /// <returns>A task tracking the assertions.</returns>
    [Test]
    public async Task Decode_HiddenKeyframe_OutputsNothingUntilDisplayed()
    {
        const byte HiddenKeyframeFirstByte = 0x80;
        const byte DisplayFirstSlot = 0x88;
        var key = Convert.FromHexString(Vp9DecoderFixtures.Red);
        key[0] = HiddenKeyframeFirstByte;
        using var decoder = Open(Side, Side);
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(key, 0), frames);
        await Assert.That(frames.Count).IsEqualTo(0);
        decoder.Decode(Packet([DisplayFirstSlot], 0), frames);
        await Assert.That(frames.Count).IsEqualTo(1);
    }

    /// <summary>Checks that disposing twice is harmless and that a disposed decoder refuses packets and ignores recycled pictures.</summary>
    /// <returns>A task tracking the assertions.</returns>
    [Test]
    public async Task Dispose_Twice_RefusesFurtherUse()
    {
        var decoder = Open(Side, Side);
        decoder.Dispose();
        decoder.Dispose();
        decoder.Recycle(new(Side, Side, 0));
        await Assert.That(() => decoder.Decode(Packet(Convert.FromHexString(Vp9DecoderFixtures.Red), 0), [])).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks that a picture with other sample precision or a different layout is not kept for reuse.</summary>
    /// <returns>A task tracking the reuse assertions.</returns>
    [Test]
    public async Task Recycle_PicturesThatDoNotFit_AreNotReused()
    {
        using var decoder = Open(Side, Side);
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(Convert.FromHexString(OddRed), 0), frames);
        var shown = frames.Single();
        decoder.Recycle(new(OddWidth, OddHeight, 0, 1, 1, TenBits));
        decoder.Recycle(new(OddWidth + 1, OddHeight, 0));
        decoder.Recycle(new(OddWidth, OddHeight + 1, 0));
        decoder.Recycle(new(OddWidth, OddHeight, 0, 0, 1));
        decoder.Recycle(new(OddWidth, OddHeight, 0, 1, 0));
        decoder.Recycle(shown);
        frames.Clear();
        decoder.Decode(Packet(Convert.FromHexString(OddRed), 0), frames);
        await Assert.That(ReferenceEquals(shown, frames.Single())).IsTrue();
    }

    /// <summary>Checks that a recycled picture with other dimensions than the coded picture is replaced by a new one.</summary>
    /// <returns>A task tracking the allocation assertion.</returns>
    [Test]
    public async Task Decode_SpareOfAnotherSize_AllocatesANewPicture()
    {
        using var decoder = Open(Side, Side);
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(Convert.FromHexString(OddRed), 0), frames);
        var shown = frames.Single();
        decoder.Recycle(shown);
        frames.Clear();
        decoder.Decode(Packet(Convert.FromHexString(Vp9DecoderFixtures.TiledRed), 0), frames);
        await Assert.That(ReferenceEquals(shown, frames.Single())).IsFalse();
        await Assert.That(frames.Single().Width).IsEqualTo(Vp9DecoderFixtures.TileWidth);
    }

    /// <summary>Checks which tracks get a decoder and the reorder depth that goes with it.</summary>
    /// <param name="kind">The track kind.</param>
    /// <param name="codec">The track codec.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="supported">Whether the track is a usable VP9 picture track.</param>
    /// <returns>A task tracking the assertions.</returns>
    [Test]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp9, Side, Side, true)]
    [Arguments(MediaTrackKind.Audio, MediaCodec.Vp9, Side, Side, false)]
    [Arguments(MediaTrackKind.Video, MediaCodec.H264, Side, Side, false)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp9, 0, Side, false)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp9, Side, 0, false)]
    public async Task Create_TrackMetadata_DecidesSupport(MediaTrackKind kind, MediaCodec codec, int width, int height, bool supported)
    {
        MediaTrack track = new(0, kind, codec, 0, 0, 0, width, height, default);
        using var decoder = Vp9Decoder.Create(track);
        await Assert.That(decoder is not null).IsEqualTo(supported);
        await Assert.That(Vp9Decoder.ReorderDepth(track)).IsEqualTo(supported ? 0 : -1);
    }

    /// <summary>Checks that a multi-column frame without room for the first tile size is refused.</summary>
    /// <param name="tiles">The bytes after the compressed header.</param>
    /// <returns>A task tracking the rejection.</returns>
    [Test]
    [Arguments(new byte[] { 1, 2, 3, 4 })]
    [Arguments(new byte[] { 0, 0, 0, 0, 1, 2, 3 })]
    [Arguments(new byte[] { 255, 255, 255, 255, 1, 2, 3 })]
    public async Task Decode_BadTileLength_ThrowsInvalidData(byte[] tiles)
    {
        var frame = new Vp9TestHeader { Width = Vp9DecoderFixtures.TileWidth, TileColumnBits = { true } }.BuildFrame(tiles);
        using var decoder = Open(Side, Side);
        await Assert.That(() => decoder.Decode(Packet(frame, 0), [])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture with more luma samples than the decoder allows is refused before any memory is reserved.</summary>
    /// <returns>A task tracking the rejection.</returns>
    [Test]
    public async Task Decode_TooManySamples_ThrowsInvalidData()
    {
        const int HugeSide = 8000;
        var frame = new Vp9TestHeader { Width = HugeSide, Height = HugeSide, TileColumnBits = { false } }.BuildFrame(Convert.FromHexString("01020304"));
        using var decoder = Open(Side, Side);
        await Assert.That(() => decoder.Decode(Packet(frame, 0), [])).Throws<InvalidDataException>();
    }

    /// <summary>Copies one VP9 payload into a reusable packet shape.</summary>
    /// <param name="bytes">The coded bytes.</param>
    /// <param name="time">The packet presentation time.</param>
    /// <returns>The populated packet.</returns>
    private static MediaPacket Packet(ReadOnlySpan<byte> bytes, double time)
    {
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, time, 0, true));
        return packet;
    }

    /// <summary>Hashes the three coded planes in wire order.</summary>
    /// <param name="frame">The independently reconstructed picture.</param>
    /// <returns>The uppercase SHA-256 digest.</returns>
    private static string PlaneHash(VideoFrame frame)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(frame.Y);
        hash.AppendData(frame.U);
        hash.AppendData(frame.V);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Opens a managed decoder through the public factory.</summary>
    /// <param name="width">The coded width.</param>
    /// <param name="height">The coded height.</param>
    /// <returns>The VP9 decoder.</returns>
    /// <exception cref="InvalidOperationException">The VP9 decoder is missing.</exception>
    private static Vp9Decoder Open(int width, int height) =>
        (VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.Vp9, 0, 0, 0, width, height, default)) as Vp9Decoder)
        ?? throw new InvalidOperationException("The VP9 decoder is missing.");
}
