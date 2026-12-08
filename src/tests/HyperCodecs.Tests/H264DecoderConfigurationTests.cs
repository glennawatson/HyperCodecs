// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks how the H.264 decoder reads its configuration and how it handles packets that change the stream.</summary>
public sealed class H264DecoderConfigurationTests
{
    /// <summary>The number of reordered frames the tests write.</summary>
    private const int ReorderFrames = 2;

    /// <summary>The size of the byte stream the tests write start codes into.</summary>
    private const int FourBytes = 4;

    /// <summary>The number of macroblocks of the default progressive frame.</summary>
    private const int FrameMacroblocks = 4;

    /// <summary>The seed of the first picture of a test.</summary>
    private const int FirstSeed = 10;

    /// <summary>The seed of the second picture of a test.</summary>
    private const int SecondSeed = 50;

    /// <summary>The picture order count of the second picture of a test.</summary>
    private const int SecondOrder = 4;

    /// <summary>The height in map units of a progressive stream that is the same size as the default interlaced one.</summary>
    private const int TallHeight = 4;

    /// <summary>The number of threads that makes the decoder use workers.</summary>
    private const int Workers = 2;

    /// <summary>The luma lines that each unit of the bottom crop offset removes in 4:2:0 video.</summary>
    private const int CropUnit = 2;

    /// <summary>The IDR picture number of the third picture of a test.</summary>
    private const int ThirdPictureIdentifier = 2;

    /// <summary>The number of pictures a test of three pictures gives.</summary>
    private const int ThreePictures = 3;

    /// <summary>The width and height of the track the tests make.</summary>
    private const int TrackSide = 32;

    /// <summary>The start of a decoder configuration record with no parameter sets: version, profile, compatibility, level and length size.</summary>
    private static readonly byte[] RecordStart = [1, H264TestSequenceParameterSet.MainProfile, 0, 30, 0xFF];

    /// <summary>One sequence parameter set in a configuration whose set is cut short: the count, the length, and three bytes where more are due.</summary>
    private static readonly byte[] SetCutShort = [0xE1, 0, 0x40, 1, 2, 3];

    /// <summary>Checks that a track with no configuration, a damaged one, or one without a sequence parameter set is refused.</summary>
    /// <param name="kind">Which configuration the track has.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Empty")]
    [Arguments("CutInTheLength")]
    [Arguments("CutInTheSet")]
    [Arguments("NoSets")]
    public async Task Create_WithABadConfiguration_IsNotSupported(string kind)
    {
        var track = TrackWith(ConfigurationOf(kind));

        await Assert.That(() => H264Decoder.Create(track)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that the same bad configurations are given up quietly by the functions that only look at them.</summary>
    /// <param name="kind">Which configuration the track has.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Empty")]
    [Arguments("CutInTheLength")]
    [Arguments("CutInTheSet")]
    [Arguments("NoSets")]
    public async Task Inspect_WithABadConfiguration_GivesNothing(string kind)
    {
        var configuration = ConfigurationOf(kind);
        var track = TrackWith(configuration);

        await Assert.That(H264Decoder.ReadSets(track, out _)?.FirstSequenceParameterSet()).IsNull();
        await Assert.That(H264Decoder.ConfiguredSize(configuration)).IsNull();
        await Assert.That(H264Decoder.ReorderDepth(track)).IsEqualTo(-1);
    }

    /// <summary>Checks that a configuration record gives its sets, its size, and the reorder depth the sequence says.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Inspect_WithAConfigurationRecord_GivesWhatItHolds()
    {
        var sequenceParameterSet = new H264TestSequenceParameterSet { VideoUsabilityInformation = new() { ReorderFrames = ReorderFrames }, CropBottom = 1 };
        var track = H264TestDecoder.MakeTrack(sequenceParameterSet, new());
        var sets = H264Decoder.ReadSets(track, out var lengthSize);
        var size = H264Decoder.ConfiguredSize(track.Configuration.Span);

        await Assert.That(sets).IsNotNull();
        await Assert.That(lengthSize).IsEqualTo(FourBytes);
        await Assert.That(size).IsNotNull();
        await Assert.That(size?.Height).IsEqualTo(sequenceParameterSet.Height - (sequenceParameterSet.CropBottom * CropUnit));
        await Assert.That(H264Decoder.ReorderDepth(track)).IsEqualTo(ReorderFrames);
    }

    /// <summary>Checks that a sequence that does not say how many frames are reordered gives the depth its level allows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReorderDepth_WithoutRestriction_UsesTheFramesTheLevelAllows()
    {
        var sequenceParameterSet = new H264TestSequenceParameterSet();
        var track = H264TestDecoder.MakeTrack(sequenceParameterSet, new());

        await Assert.That(H264Decoder.ReorderDepth(track)).IsEqualTo(H264SequenceParameterSetReader.Read(sequenceParameterSet.BuildPayload()).DecodedPictureBufferFrames);
    }

    /// <summary>Checks that a configuration written as a byte stream with start codes gives its sets and no length size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSets_WithAByteStream_GivesNoLengthSize()
    {
        byte[] startCode = [0, 0, 0, 1];
        byte[] configuration = [.. startCode, .. new H264TestSequenceParameterSet().Build(), .. startCode, .. new H264TestPictureParameterSet().Build()];
        var track = TrackWith(configuration);
        var sets = H264Decoder.ReadSets(track, out var lengthSize);

        await Assert.That(sets).IsNotNull();
        await Assert.That(sets?.GetPictureParameterSet(0)).IsNotNull();
        await Assert.That(lengthSize).IsEqualTo(0);
        await Assert.That(() => H264Decoder.Create(track)).ThrowsNothing();
    }

    /// <summary>Checks that a packet whose lengths run past its end is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_WithABadLength_Throws()
    {
        using var decoder = H264TestDecoder.Create(new(), new());
        var packet = new MediaPacket();
        byte[] data = [0, 0, 0, 9, 1];
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, isKey: true));

        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the decoder moves between its two engines as the stream needs, giving out every picture on the way.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_StreamsThatSwitchEngines_GiveEveryPicture()
    {
        var interlaced = new H264TestSequenceParameterSet { FrameMacroblocksOnly = false };
        var progressive = new H264TestSequenceParameterSet { HeightMapUnits = TallHeight };
        var pictureParameterSet = new H264TestPictureParameterSet();
        var first = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, Macroblocks = Enumerable.Range(FirstSeed, interlaced.FrameMacroblocks).ToArray() }.Build(interlaced, pictureParameterSet);
        var second = new H264TestSlice
        {
            IsInstantaneousDecodingRefresh = true,
            InstantaneousDecodingRefreshPictureIdentifier = 1,
            Macroblocks = Enumerable.Range(SecondSeed, progressive.FrameMacroblocks).ToArray(),
        }.Build(progressive, pictureParameterSet);
        var third = new H264TestSlice
        {
            IsInstantaneousDecodingRefresh = true,
            InstantaneousDecodingRefreshPictureIdentifier = ThirdPictureIdentifier,
            Macroblocks = Enumerable.Range(FirstSeed, interlaced.FrameMacroblocks).ToArray(),
        }.Build(interlaced, pictureParameterSet);

        using var decoder = H264TestDecoder.Create(interlaced, pictureParameterSet);
        List<VideoFrame> output = [];
        decoder.Decode(H264TestDecoder.MakePacket(first, 0), output);
        decoder.Decode(H264TestDecoder.MakePacket([progressive.Build(), pictureParameterSet.Build(), .. second], 1), output);
        decoder.Decode(H264TestDecoder.MakePacket([interlaced.Build(), pictureParameterSet.Build(), .. third], SecondOrder), output);
        decoder.Flush(output);

        await Assert.That(output).Count().IsEqualTo(ThreePictures);
    }

    /// <summary>Checks that a picture made of more slices than it has macroblocks is refused, and that decoding goes on with the next picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MoreSlicesThanMacroblocks_ThrowsAndRecovers()
    {
        var sequenceParameterSet = new H264TestSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var tooMany = new List<byte[]>();
        for (var slice = 0; slice <= FrameMacroblocks; slice++)
        {
            tooMany.AddRange(new H264TestSlice
            { IsInstantaneousDecodingRefresh = true, FirstMacroblock = slice % FrameMacroblocks, Macroblocks = [FirstSeed] }.Build(sequenceParameterSet, pictureParameterSet));
        }

        using var decoder = H264TestDecoder.Create(sequenceParameterSet, pictureParameterSet);
        await Assert.That(() => decoder.Decode(H264TestDecoder.MakePacket([.. tooMany], 0), [])).Throws<InvalidDataException>();

        var good = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = Enumerable.Range(SecondSeed, FrameMacroblocks).ToArray() }.Build(sequenceParameterSet, pictureParameterSet);
        List<VideoFrame> output = [];
        decoder.Decode(H264TestDecoder.MakePacket(good, 1), output);
        decoder.Flush(output);

        await Assert.That(output).Count().IsEqualTo(1);
    }

    /// <summary>Checks that a picture sent as several slices in one packet decodes, even when a later slice is longer than the earlier ones, with and without worker threads.</summary>
    /// <param name="threads">The number of threads the decoder may use.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(Workers)]
    public async Task Decode_PictureInSeveralSlices_DecodesEveryMacroblock(int threads)
    {
        var sequenceParameterSet = new H264TestSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var small = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = [FirstSeed] }.Build(sequenceParameterSet, pictureParameterSet);
        var large = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, FirstMacroblock = 1, Macroblocks = Enumerable.Range(FirstSeed + 1, FrameMacroblocks - 1).ToArray() }.Build(sequenceParameterSet, pictureParameterSet);

        using var decoder = H264TestDecoder.Create(sequenceParameterSet, pictureParameterSet);
        decoder.MaximumThreads = threads;
        List<VideoFrame> output = [];
        decoder.Decode(H264TestDecoder.MakePacket([.. small, .. large], 0), output);
        decoder.Flush(output);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        for (var index = 0; index < FrameMacroblocks; index++)
        {
            expected.PutFrameMacroblock(FirstSeed + index, index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks);
        }

        await Assert.That(output).Count().IsEqualTo(1);
        await Assert.That(expected.Matches(output[0])).IsTrue();
    }

    /// <summary>Checks that a reference picture store that has seen no picture holds no frames.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReferenceStore_WithoutPictures_HoldsNoFrames() => await Assert.That(new H264DecodedPictureBuffer().Frames).Count().IsEqualTo(0);

    /// <summary>Makes a track with a configuration.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The track.</returns>
    private static MediaTrack TrackWith(byte[] configuration) => new(0, MediaTrackKind.Video, MediaCodec.H264, 0, 0, 0, TrackSide, TrackSide, configuration);

    /// <summary>Makes the bad configurations the tests use.</summary>
    /// <param name="kind">Which configuration.</param>
    /// <returns>The bytes.</returns>
    private static byte[] ConfigurationOf(string kind) => kind switch
    {
        "Empty" => [],
        "CutInTheLength" => [.. RecordStart, 0xE1, 0],
        "CutInTheSet" => [.. RecordStart, .. SetCutShort],
        _ => [.. RecordStart, 0xE0],
    };
}
