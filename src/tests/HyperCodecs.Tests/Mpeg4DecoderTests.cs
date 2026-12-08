// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Exercises the MPEG-4 Part 2 decoder with hand-made headers and macroblocks.</summary>
public sealed class Mpeg4DecoderTests
{
    /// <summary>The width and height of a one macroblock layer.</summary>
    private const int MacroblockSide = 16;

    /// <summary>The width and height of a block.</summary>
    private const int BlockSide = 8;

    /// <summary>The luminance constant coefficient difference the tests code.</summary>
    private const int LumaDifference = 10;

    /// <summary>The sample a luminance difference gives at the default quantiser: the midpoint plus twice the difference.</summary>
    private const int LumaSample = 148;

    /// <summary>The time of the second packet of the tests.</summary>
    private const double LaterTime = 2;

    /// <summary>A picture size that H.263 does not have.</summary>
    private const int OddSize = 17;

    /// <summary>The size of a packet that is too big to be a stub.</summary>
    private const int MaximumStubBytes = 20;

    /// <summary>The first byte after a plane start code of a bidirectional picture.</summary>
    private const byte BidirectionalHeader = 0x80;

    /// <summary>The profile and level byte after a sequence start code.</summary>
    private const byte SequenceProfile = 0xF5;

    /// <summary>The number of bytes that follow a stored picture's header.</summary>
    private const int PackedTailFiller = 8;

    /// <summary>The first bytes of a picture with a short video header: its start code and the rest of the first header bytes.</summary>
    private static readonly byte[] ShortHeaderBytes = [0x00, 0x00, 0x80, 0x02, 0x00, 0x00, 0x00, 0x00];

    /// <summary>Checks that an intra picture of flat blocks decodes to flat samples.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FlatIntraMacroblock_GivesFlatSamples()
    {
        var layer = new Mpeg4TestLayer { Width = MacroblockSide, Height = MacroblockSide };
        using var decoder = Mpeg4TestStreams.Decoder(layer);

        var frames = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], 0, 0)).IsEqualTo((byte)LumaSample);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], BlockSide - 1, BlockSide - 1)).IsEqualTo((byte)LumaSample);
    }

    /// <summary>Checks that tracks the decoder cannot read give no decoder, and that a size alone is enough.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_TrackConfiguration_DecidesWhetherThereIsADecoder()
    {
        var unsupported = new Mpeg4TestLayer { Shape = 1 }.ToBytes();

        await Assert.That(Mpeg4Decoder.Create(Track(unsupported, 0))).IsNull();
        await Assert.That(Mpeg4Decoder.Create(Track([], 0))).IsNull();
        using var sized = Mpeg4Decoder.Create(Track([], MacroblockSide));
        await Assert.That(sized).IsNotNull();
        await Assert.That(Required.Value(sized).Width).IsEqualTo(MacroblockSide);
    }

    /// <summary>Checks the number of pictures a track's decoder holds back.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReorderDepth_Track_GivesTheHoldBack()
    {
        var unsupported = new Mpeg4TestLayer { Shape = 1 }.ToBytes();
        var lowDelay = new Mpeg4TestLayer().ToBytes();
        var reordering = new Mpeg4TestLayer { ControlParameters = true, LowDelay = false }.ToBytes();

        await Assert.That(Mpeg4Decoder.ReorderDepth(Track(unsupported, 0))).IsEqualTo(-1);
        await Assert.That(Mpeg4Decoder.ReorderDepth(Track(lowDelay, 0))).IsEqualTo(0);
        await Assert.That(Mpeg4Decoder.ReorderDepth(Track(reordering, 0))).IsEqualTo(1);
    }

    /// <summary>Checks that a decoder that reorders holds a picture back until it is flushed, and that a flushed decoder holds nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flush_HeldBackPicture_IsOutputOnce()
    {
        var layer = Layer(true);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var output = new List<VideoFrame>();

        var decoded = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));
        decoder.Flush(output);
        decoder.Flush(output);

        await Assert.That(decoded.Count).IsEqualTo(0);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a low delay decoder outputs each picture as it decodes it, and so has nothing to flush.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flush_LowDelayDecoder_HasNothingToOutput()
    {
        var layer = Layer(false);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var output = new List<VideoFrame>();
        _ = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));

        decoder.Flush(output);

        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that a picture with no data repeats the last picture when the decoder is flushed, with the time of that packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flush_AfterAPictureWithNoData_OutputsTheLastPictureAtTheLastTime()
    {
        var layer = Layer(false);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var output = new List<VideoFrame>();
        _ = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));
        var skipped = Mpeg4TestStreams.Decode(decoder, new Mpeg4TestPlane { Type = Mpeg4TestPlane.Predicted, Coded = false }.Begin(layer).ToArray(), LaterTime);

        decoder.Flush(output);

        await Assert.That(skipped.Count).IsEqualTo(0);
        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(output[0].Time).IsEqualTo(LaterTime);
    }

    /// <summary>Checks that a layer header that repeats the one before it is not read again.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RepeatedLayerHeader_DecodesEveryPicture()
    {
        var layer = Layer(false);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        byte[] packet = [.. layer.ToBytes(), .. IntraPicture(layer)];

        var first = Mpeg4TestStreams.Decode(decoder, packet);
        var second = Mpeg4TestStreams.Decode(decoder, packet, 1);

        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(second.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a predicted picture with no reference is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PredictedPictureWithoutAReference_ThrowsInvalidData()
    {
        var layer = Layer(false);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var data = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Predicted }.Begin(layer).ToArray();

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, data)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a packet with no picture is ignored when it is small, and refused when it is large and no layer header came before.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PacketWithoutAPicture_IsIgnoredOrRefused()
    {
        using var decoder = Required.Value(Mpeg4Decoder.Create(Track([], MacroblockSide)));
        var stub = new byte[1];
        var large = new byte[MaximumStubBytes];

        await Assert.That(Mpeg4TestStreams.Decode(decoder, stub).Count).IsEqualTo(0);
        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, large)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture before any layer header is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PictureBeforeAnyLayerHeader_ThrowsInvalidData()
    {
        using var decoder = Required.Value(Mpeg4Decoder.Create(Track([], MacroblockSide)));
        var data = new Mpeg4TestPlane().Begin(new()).ToArray();

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, data)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture with a short video header of a size H.263 does not have is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortHeaderOfAnUnsupportedSize_ThrowsNotSupported()
    {
        using var decoder = Mpeg4TestStreams.Decoder(new Mpeg4TestLayer { Width = OddSize, Height = OddSize });

        await Assert.That(() => Mpeg4TestStreams.Decode(decoder, ShortHeaderBytes)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a cancelled token stops the decode before the picture is read.</summary>
    /// <param name="cancellationToken">The token the test runner cancels.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CancelledToken_ThrowsOperationCanceled(CancellationToken cancellationToken)
    {
        var layer = Layer(false);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await source.CancelAsync();
        var packet = Mpeg4TestStreams.Packet(IntraPicture(layer), 0);

        await Assert.That(() => decoder.Decode(packet, [], source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks that a frame is recycled when it matches the layer, and that a frame of another size is not kept.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Recycle_Frames_AreKeptOnlyWhenTheyMatch()
    {
        var layer = Layer(false);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var frames = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));
        using var sized = Required.Value(Mpeg4Decoder.Create(Track([], MacroblockSide)));

        decoder.Recycle(frames[0]);
        decoder.Recycle(new(BlockSide, BlockSide, 0));
        sized.Recycle(new(MacroblockSide, MacroblockSide, 0));
        sized.Recycle(new(BlockSide, BlockSide, 0));

        await Assert.That(() => decoder.Recycle(TestArguments.Null<VideoFrame>())).Throws<ArgumentNullException>();
        var again = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer), 1);
        await Assert.That(again.Count).IsEqualTo(1);
    }

    /// <summary>Checks that reset forgets the held back picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_HeldBackPicture_IsForgotten()
    {
        var layer = Layer(true);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var output = new List<VideoFrame>();
        _ = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));

        decoder.Reset();
        decoder.Flush(output);

        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that pictures with a short video header are decoded, recycled, reset and disposed through the H.263 decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortHeaderPictures_UseTheH263Decoder()
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mpeg4-short-header.avi")));
        var index = container.FindTrack(MediaTrackKind.Video);
        var decoder = Required.Value(VideoDecoders.Create(container.Tracks[index]));
        var packet = new MediaPacket();
        var frames = new List<VideoFrame>();
        while (frames.Count == 0 && container.ReadPacket(packet))
        {
            decoder.Decode(packet, frames);
        }

        decoder.Recycle(new(BlockSide, BlockSide, 0));
        decoder.Reset();
        decoder.Dispose();

        await Assert.That(frames.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a configuration that is cut short gives no decoder, rather than an error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_TruncatedConfiguration_GivesNoDecoder()
    {
        var whole = Layer(false).ToBytes();

        for (var length = 1; length < whole.Length; length++)
        {
            var track = Track(whole[..length], 0);
            using var decoder = Mpeg4Decoder.Create(track);
            await Assert.That(decoder is null || length == whole.Length).IsTrue();
        }
    }

    /// <summary>Checks that a packet that begins a new sequence is decoded whole, and not as the stored picture of a DivX packed packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SequenceStartAfterAPackedTail_DecodesThePacket()
    {
        var layer = Layer(false);
        var intra = IntraPicture(layer);
        byte[] identification = [0, 0, 1, Mpeg4StartCodes.UserData, .. "DivX501b481p"u8];
        byte[] tail = [0, 0, 1, Mpeg4TestPlane.StartCode, BidirectionalHeader, .. new byte[PackedTailFiller]];
        byte[] sequence = [0, 0, 1, Mpeg4StartCodes.Sequence, SequenceProfile];
        using var decoder = Mpeg4TestStreams.Decoder(layer);

        var first = Mpeg4TestStreams.Decode(decoder, [.. identification, .. intra, .. tail]);
        var second = Mpeg4TestStreams.Decode(decoder, [.. sequence, .. intra], LaterTime);

        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(second.Count).IsEqualTo(1);
    }

    /// <summary>Checks that stuffing codes before a macroblock of a predicted picture are skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_StuffingBeforeAPredictedMacroblock_IsSkipped()
    {
        var layer = Layer(false);
        using var decoder = Mpeg4TestStreams.Decoder(layer);
        var anchor = Mpeg4TestStreams.Decode(decoder, IntraPicture(layer));
        var plane = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Predicted };
        var bits = plane.Begin(layer);
        Mpeg4TestMacroblocks.PredictedStuffing(bits);
        Mpeg4TestMacroblocks.PredictedType(bits, 0, 0);
        Mpeg4TestMacroblocks.InterLumaPattern(bits, 0);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);
        Mpeg4TestMacroblocks.Motion(bits, 0, plane.ForwardCode);

        var frames = Mpeg4TestStreams.Decode(decoder, Mpeg4TestStreams.Finish(bits), LaterTime);

        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(Mpeg4TestStreams.Luma(frames[0], 0, 0)).IsEqualTo(Mpeg4TestStreams.Luma(anchor[0], 0, 0));
    }

    /// <summary>Makes a layer of one macroblock.</summary>
    /// <param name="reordering">Whether the layer states that its pictures are not in display order.</param>
    /// <returns>The layer.</returns>
    private static Mpeg4TestLayer Layer(bool reordering) =>
        new() { Width = MacroblockSide, Height = MacroblockSide, ControlParameters = reordering, LowDelay = !reordering };

    /// <summary>Makes a track that has the bytes as its configuration.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="size">The width and height of the track.</param>
    /// <returns>The track.</returns>
    private static MediaTrack Track(byte[] configuration, int size) =>
        new(0, MediaTrackKind.Video, MediaCodec.Mpeg4Visual, 0, 0, 0, size, size, configuration);

    /// <summary>Makes an intra picture of one flat macroblock.</summary>
    /// <param name="layer">The layer.</param>
    /// <returns>The picture.</returns>
    private static byte[] IntraPicture(Mpeg4TestLayer layer)
    {
        var blocks = Enumerable.Repeat(Mpeg4TestBlock.Flat(LumaDifference), Mpeg4TestMacroblocks.BlockCount).ToArray();
        return Mpeg4TestStreams.IntraPlane(layer, new(), new Mpeg4TestIntra { Blocks = blocks });
    }
}
