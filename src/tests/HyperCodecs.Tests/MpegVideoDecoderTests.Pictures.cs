// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests how the MPEG video decoder keeps a first field between packets and what it does with extra pictures.</summary>
public sealed partial class MpegVideoDecoderTests
{
    /// <summary>Checks that a reset forgets a first field, so a later pair of fields in two packets gives one frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_AfterTheFirstField_ForgetsIt()
    {
        using var decoder = CreateInterlaced();
        List<VideoFrame> output = [];
        decoder.Decode(Packet(Field(TopFieldExtension)), output);
        decoder.Reset();
        decoder.Decode(Packet(Field(TopFieldExtension)), output);
        decoder.Decode(Packet(Field(BottomFieldExtension)), output);
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a predicted second field in its own packet is decoded from the first field that was kept.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PredictedSecondFieldInItsOwnPacket_GivesOneFrame()
    {
        using var decoder = CreateInterlaced();
        List<VideoFrame> output = [];
        decoder.Decode(Packet(Field(TopFieldExtension)), output);
        decoder.Decode(Packet([.. PredictedPicture, .. PredictedBottomFieldExtension, .. PredictedIntraSlice]), output);
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a packet with two whole frames in it is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TwoFramesInOnePacket_ThrowsInvalidData()
    {
        using var decoder = Open();
        var packet = Packet([.. Picture, .. Slice], [.. Picture, .. Slice]);
        await Assert.That(() => decoder.Decode(packet, [])).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Checks that a reset drops a decoded picture that is held back for reordering.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_WithAPictureHeldBack_DropsIt()
    {
        using var decoder = Open();
        List<VideoFrame> output = [];
        decoder.Decode(Packet([.. Picture, .. Slice]), output);
        decoder.Reset();
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that a track with no picture size has no decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_TrackWithoutASize_GivesNoDecoder()
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Mpeg1Video, 0, 0, 0, 0, 0, Sequence.ToArray());
        await Assert.That(MpegVideoDecoder.Create(track)).IsNull();
    }

    /// <summary>Checks the reorder depth of a low-delay sequence, and that a sequence with a scalable extension is refused.</summary>
    /// <param name="extension">The extension after the sequence header.</param>
    /// <param name="expected">The depth.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[] { 0x00, 0x00, 0x01, 0xB5, 0x14, 0x82, 0x00, 0x01, 0x00, 0x80 }, 0)]
    [Arguments(new byte[] { 0x00, 0x00, 0x01, 0xB5, 0x14, 0x82, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x01, 0xB5, 0x50, 0x00, 0x00, 0x00 }, -1)]
    public async Task ReorderDepth_SequenceExtension_GivesTheDepth(byte[] extension, int expected)
    {
        byte[] configuration = [.. Sequence, .. extension];
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Mpeg2Video, 0, 0, 0, Side, Side, configuration);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(expected);
    }

    /// <summary>Opens an MPEG-1 decoder for the 16 by 16 sequence.</summary>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidOperationException">The factory does not create the decoder.</exception>
    private static VideoDecoder Open() =>
        VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.Mpeg1Video, 0, 0, 0, Side, Side, Sequence.ToArray())) ?? throw new InvalidOperationException(Mpeg1Unavailable);
}
