// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Checks VP6 decoding against files from On2's encoder, whose pictures FFmpeg decoded for the recorded hashes, and the decoder's handling of tracks and packets.</summary>
public sealed class Vp6DecoderTests
{
    /// <summary>The coded width of the synthetic pictures.</summary>
    private const int CodedWidth = Vp6Geometry.MacroblockSize;

    /// <summary>The macroblock rows of the synthetic pictures.</summary>
    private const int TallRows = 2;

    /// <summary>The coded height of the synthetic pictures.</summary>
    private const int CodedHeight = Vp6Geometry.MacroblockSize * TallRows;

    /// <summary>The seed of the random levels.</summary>
    private const uint Seed = 6;

    /// <summary>The position of a key picture's partition offset.</summary>
    private const int PartitionOffsetPosition = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The frames a key and an inter picture make.</summary>
    private const int TwoFrames = 2;

    /// <summary>Checks that every picture of a Flash Video file matches its recorded hash, alpha plane included.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Vp6BuiltFixtures.Flash)]
    [Arguments(Vp6BuiltFixtures.Extreme)]
    [Arguments(Vp6BuiltFixtures.Huffman)]
    [Arguments(Vp6BuiltFixtures.Alpha)]
    public Task Pictures_MatchTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name, Vp6BuiltFixtures.FlvExtension);

    /// <summary>Checks that every picture of an AVI file, bottom-up or top-down, interlaced or not, matches its recorded hash.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Vp6BuiltFixtures.InterlacedSquare)]
    [Arguments(Vp6BuiltFixtures.InterlacedTall)]
    [Arguments(Vp6BuiltFixtures.Simple)]
    public Task Pictures_Avi_MatchTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name, Vp6BuiltFixtures.AviExtension);

    /// <summary>Checks that the Flash Video reader names the VP6 codecs and passes the crop byte on.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <param name="codec">The expected codec.</param>
    /// <param name="width">The expected visible width.</param>
    /// <param name="height">The expected visible height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [Test]
    [Arguments(Vp6BuiltFixtures.Flash, MediaCodec.Vp6Flash, 46, 31)]
    [Arguments(Vp6BuiltFixtures.Huffman, MediaCodec.Vp6Flash, 63, 45)]
    [Arguments(Vp6BuiltFixtures.Alpha, MediaCodec.Vp6Alpha, 47, 31)]
    public async Task Open_Vp6Track_DescribesCodecAndSize(string name, MediaCodec codec, int width, int height)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}{Vp6BuiltFixtures.FlvExtension}");
        using var container = MediaContainers.Open(path) ?? throw new InvalidDataException($"{name} did not open.");
        var track = container.Tracks[container.FindTrack(MediaTrackKind.Video)];
        await Assert.That(track.Codec).IsEqualTo(codec);
        await Assert.That(track.Width).IsEqualTo(width);
        await Assert.That(track.Height).IsEqualTo(height);
        await Assert.That(track.Configuration.Length).IsEqualTo(1);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(0);
    }

    /// <summary>Checks that a VP6 track from AVI, whose rows are coded bottom first, comes out flipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BottomUpTrack_FlipsTheRows()
    {
        var picture = TallKeyPicture();
        var topDown = DecodeOne(Track(MediaCodec.Vp6Flash, CodedWidth, CodedHeight), picture);
        var bottomUp = DecodeOne(Track(MediaCodec.Vp6, CodedWidth, CodedHeight), picture);
        for (var row = 0; row < CodedHeight; row++)
        {
            await Assert.That(bottomUp.Y.AsSpan(row * CodedWidth, CodedWidth).SequenceEqual(topDown.Y.AsSpan((CodedHeight - 1 - row) * CodedWidth, CodedWidth))).IsTrue();
        }
    }

    /// <summary>Checks how the visible size comes from the crop byte or the track size.</summary>
    /// <param name="trackWidth">The width the track declares.</param>
    /// <param name="trackHeight">The height the track declares.</param>
    /// <param name="crop">The crop byte, or -1 for none.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CodedWidth - 3, CodedHeight - 5, -1, CodedWidth - 3, CodedHeight - 5)]
    [Arguments(0, 0, -1, CodedWidth, CodedHeight)]
    [Arguments(CodedWidth * 2, CodedHeight, -1, CodedWidth, CodedHeight)]
    [Arguments(CodedWidth, CodedHeight * 2, -1, CodedWidth, CodedHeight)]
    [Arguments(0, 0, 0x21, CodedWidth - 2, CodedHeight - 1)]
    public async Task Decode_VisibleSize_FollowsTheCropOrTrack(int trackWidth, int trackHeight, int crop, int width, int height)
    {
        var frame = DecodeOne(Track(MediaCodec.Vp6Flash, trackWidth, trackHeight, crop), TallKeyPicture());
        await Assert.That(frame.Width).IsEqualTo(width);
        await Assert.That(frame.Height).IsEqualTo(height);
        await Assert.That(frame.Alpha.Length).IsEqualTo(0);
    }

    /// <summary>Checks that the largest crop of a one-macroblock picture leaves one sample.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LargestCrop_LeavesOneSample()
    {
        const int LargestCrop = 0xFF;
        var picture = new Vp6TestPictureWriter().Write(new(), new Vp6TestMacroblock(Vp6Mode.Intra));
        var frame = DecodeOne(Track(MediaCodec.Vp6Flash, 0, 0, LargestCrop), picture);
        await Assert.That(frame.Width).IsEqualTo(1);
        await Assert.That(frame.Height).IsEqualTo(1);
    }

    /// <summary>Checks that a VP6A packet decodes its colour and alpha pictures.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AlphaPacket_FillsTheAlphaPlane()
    {
        var colour = TallKeyPicture();
        const byte Opaque = 128;
        var alpha = new Vp6TestPictureWriter(true).Write(TallKey(), new Vp6TestMacroblock(Vp6Mode.Intra), new Vp6TestMacroblock(Vp6Mode.Intra));
        var frame = DecodeOne(Track(MediaCodec.Vp6Alpha, CodedWidth, CodedHeight), AlphaPacket(colour, alpha));
        await Assert.That(frame.Alpha.Length).IsEqualTo(CodedWidth * CodedHeight);
        await Assert.That(frame.Alpha.AsSpan().ContainsAnyExcept(Opaque)).IsFalse();
        await Assert.That(frame.Y).IsEquivalentTo(DecodeOne(Track(MediaCodec.Vp6Flash, CodedWidth, CodedHeight), colour).Y);
    }

    /// <summary>Checks that a VP6A packet too short for its colour picture length is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AlphaPacketWithoutLength_Throws() =>
        await Assert.That(static () => DecodeOne(Track(MediaCodec.Vp6Alpha, 0, 0), [0x00, 0x00])).Throws<InvalidDataException>();

    /// <summary>Checks that a VP6A packet whose colour picture runs past its end is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AlphaPacketColourPastTheEnd_Throws()
    {
        var colour = TallKeyPicture();
        var packet = AlphaPacket(colour, [])[..^1];
        await Assert.That(() => DecodeOne(Track(MediaCodec.Vp6Alpha, 0, 0), packet)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a VP6A alpha picture of another size from its colour picture is rejected.</summary>
    /// <param name="columns">The alpha picture's macroblock columns.</param>
    /// <param name="rows">The alpha picture's macroblock rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(TallRows, TallRows)]
    public async Task Decode_AlphaOfAnotherSize_Throws(int columns, int rows)
    {
        var macroblocks = new Vp6TestMacroblock[columns * rows];
        for (var index = 0; index < macroblocks.Length; index++)
        {
            macroblocks[index] = new(Vp6Mode.Intra);
        }

        var alpha = new Vp6TestPictureWriter(true).Write(new() { Columns = columns, Rows = rows }, macroblocks);
        var packet = AlphaPacket(TallKeyPicture(), alpha);
        await Assert.That(() => DecodeOne(Track(MediaCodec.Vp6Alpha, 0, 0), packet)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a recycled frame is reused, that a frame of another layout is not, and that a reset forgets the key picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The decoder refused the track.</exception>
    [Test]
    public async Task Decode_RecycleAndReset_BehaveAsVideoDecoders()
    {
        var writer = new Vp6TestPictureWriter();
        var key = writer.Write(TallKey(), TallMacroblocks());
        var inter = writer.Write(new() { IsKey = false }, new Vp6TestMacroblock(Vp6Mode.InterNoVector), new Vp6TestMacroblock(Vp6Mode.InterNoVector));
        using var decoder = VideoDecoders.Create(Track(MediaCodec.Vp6Flash, CodedWidth, CodedHeight)) ?? throw new InvalidOperationException("The VP6 decoder refused the track.");
        var output = new List<VideoFrame>();
        decoder.Decode(Packet(key), output);
        decoder.Recycle(output[0]);
        decoder.Recycle(new(CodedWidth, CodedHeight, 0, 0, 0));
        decoder.Decode(Packet(inter), output);
        decoder.Flush(output);
        await Assert.That(output[1]).IsSameReferenceAs(output[0]);
        await Assert.That(output.Count).IsEqualTo(TwoFrames);
        await Assert.That(Vp6TestNullArgument.Invoke(typeof(VideoDecoder), decoder, nameof(VideoDecoder.Recycle), [typeof(VideoFrame)], [null])).IsTypeOf<ArgumentNullException>();
        await Assert.That(Vp6TestNullArgument.Invoke(typeof(VideoDecoder), decoder, nameof(VideoDecoder.Flush), [typeof(List<VideoFrame>)], [null])).IsTypeOf<ArgumentNullException>();
        decoder.Reset();
        await Assert.That(() => decoder.Decode(Packet(inter), output)).Throws<InvalidDataException>();
    }

    /// <summary>
    /// Checks that a reset decoder, which keeps its buffers, decodes like a new one: after a clip whose previous and golden
    /// pictures differ, and after a picture that failed part way.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AfterReset_MatchesANewDecoder()
    {
        var writer = new Vp6TestPictureWriter();
        var key = writer.Write(new() { Columns = 1, Rows = TallRows, IsSeparate = true, UsesHuffman = true }, TallMacroblocks());
        var inter = writer.Write(new() { IsKey = false }, new Vp6TestMacroblock(Vp6Mode.InterNoVector), new Vp6TestMacroblock(Vp6Mode.InterNoVector));
        var track = Track(MediaCodec.Vp6Flash, CodedWidth, CodedHeight);
        var expected = DecodeOne(track, key).Y;
        using var decoder = CreateDecoder(track);
        var output = new List<VideoFrame>();
        decoder.Decode(Packet(key), output);
        decoder.Decode(Packet(inter), output);
        decoder.Reset();
        decoder.Decode(Packet(key), output);
        var afterClip = output[^1].Y.ToArray();
        var partition = (key[PartitionOffsetPosition] << ByteBits) | key[PartitionOffsetPosition + 1];
        await Assert.That(() => decoder.Decode(Packet(key[..partition]), output)).Throws<InvalidDataException>();
        decoder.Reset();
        decoder.Decode(Packet(key), output);
        await Assert.That(afterClip).IsEquivalentTo(expected);
        await Assert.That(output[^1].Y).IsEquivalentTo(expected);
    }

    /// <summary>Checks that tracks the decoder does not handle are refused.</summary>
    /// <param name="codec">The codec.</param>
    /// <param name="configurationLength">The configuration length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaCodec.Vp6Flash, 2)]
    [Arguments(MediaCodec.H263, 0)]
    public async Task Create_UnsupportedTrack_IsRefused(MediaCodec codec, int configurationLength)
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, codec, 0, 0, 0, CodedWidth, CodedHeight, new byte[configurationLength]);
        await Assert.That(Vp6Decoder.Create(track)).IsNull();
        await Assert.That(Vp6Decoder.ReorderDepth(track)).IsEqualTo(-1);
    }

    /// <summary>Checks that a cancelled decode stops before it starts.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Cancelled_Throws()
    {
        using var decoder = CreateDecoder(Track(MediaCodec.Vp6Flash, 0, 0));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        Type[] parameters = [typeof(MediaPacket), typeof(List<VideoFrame>)];
        await Assert.That(() => decoder.Decode(Packet(TallKeyPicture()), [], source.Token)).Throws<OperationCanceledException>();
        await Assert.That(Vp6TestNullArgument.Invoke(typeof(VideoDecoder), decoder, nameof(VideoDecoder.Decode), parameters, [null, new List<VideoFrame>()])).IsTypeOf<ArgumentNullException>();
        await Assert.That(Vp6TestNullArgument.Invoke(typeof(VideoDecoder), decoder, nameof(VideoDecoder.Decode), parameters, [Packet(TallKeyPicture()), null])).IsTypeOf<ArgumentNullException>();
    }

    /// <summary>Gets the options of a key picture one macroblock wide and two high.</summary>
    /// <returns>The options.</returns>
    private static Vp6TestPictureOptions TallKey() => new() { Columns = 1, Rows = TallRows };

    /// <summary>Makes the two macroblocks of a tall key picture, with random levels so the rows differ.</summary>
    /// <returns>The macroblocks.</returns>
    private static Vp6TestMacroblock[] TallMacroblocks()
    {
        var random = new Vp6TestRandom(Seed);
        return [Vp6TestClips.RandomLevels(random, Vp6Mode.Intra), Vp6TestClips.RandomLevels(random, Vp6Mode.Intra)];
    }

    /// <summary>Writes a key picture one macroblock wide and two high.</summary>
    /// <returns>The picture.</returns>
    private static byte[] TallKeyPicture() => new Vp6TestPictureWriter().Write(TallKey(), TallMacroblocks());

    /// <summary>Makes a video track.</summary>
    /// <param name="codec">The codec.</param>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <returns>The track.</returns>
    private static MediaTrack Track(MediaCodec codec, int width, int height) =>
        new(0, MediaTrackKind.Video, codec, 0, 0, 0, width, height, default);

    /// <summary>Makes a video track with a crop byte.</summary>
    /// <param name="codec">The codec.</param>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="crop">The crop byte, or -1 for none.</param>
    /// <returns>The track.</returns>
    private static MediaTrack Track(MediaCodec codec, int width, int height, int crop) =>
        crop < 0 ? Track(codec, width, height) : new(0, MediaTrackKind.Video, codec, 0, 0, 0, width, height, new[] { (byte)crop });

    /// <summary>Makes a packet holding some data.</summary>
    /// <param name="data">The data.</param>
    /// <returns>The packet.</returns>
    private static MediaPacket Packet(byte[] data)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        return packet;
    }

    /// <summary>Joins a colour and an alpha picture behind the 24-bit length of the colour picture.</summary>
    /// <param name="colour">The colour picture.</param>
    /// <param name="alpha">The alpha picture.</param>
    /// <returns>The packet data.</returns>
    private static byte[] AlphaPacket(byte[] colour, byte[] alpha) =>
        [(byte)(colour.Length >> 16), (byte)(colour.Length >> 8), (byte)colour.Length, .. colour, .. alpha];

    /// <summary>Decodes one packet with a new decoder for a track.</summary>
    /// <param name="track">The track.</param>
    /// <param name="data">The packet data.</param>
    /// <returns>The frame.</returns>
    private static VideoFrame DecodeOne(MediaTrack track, byte[] data)
    {
        using var decoder = CreateDecoder(track);
        var output = new List<VideoFrame>();
        decoder.Decode(Packet(data), output);
        return output[0];
    }

    /// <summary>Creates a decoder for a track the decoder must accept.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidOperationException">The decoder refused the track.</exception>
    private static Vp6Decoder CreateDecoder(MediaTrack track) =>
        Vp6Decoder.Create(track) ?? throw new InvalidOperationException("The VP6 decoder refused the track.");
}
