// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests MPEG-2 pictures that are coded as two separate fields.</summary>
public sealed partial class MpegVideoDecoderTests
{
    /// <summary>Gets the sequence extension for an interlaced MPEG-2 sequence.</summary>
    private static ReadOnlySpan<byte> InterlacedSequenceExtension => [0x00, 0x00, 0x01, 0xB5, 0x14, 0x82, 0x00, 0x01, 0x00, 0x00];

    /// <summary>Gets the picture extension of an intra top field.</summary>
    private static ReadOnlySpan<byte> TopFieldExtension => [0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF1, 0x00, 0x00];

    /// <summary>Gets the picture extension of an intra bottom field.</summary>
    private static ReadOnlySpan<byte> BottomFieldExtension => [0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF2, 0x00, 0x00];

    /// <summary>Gets the picture extension of a predicted bottom field.</summary>
    private static ReadOnlySpan<byte> PredictedBottomFieldExtension => [0x00, 0x00, 0x01, 0xB5, 0x81, 0x1F, 0xF2, 0x00, 0x00];

    /// <summary>Gets an intra picture header with a temporal reference of one.</summary>
    private static ReadOnlySpan<byte> LaterPicture => [0x00, 0x00, 0x01, 0x00, 0x00, 0x4F, 0xFF, 0xF8];

    /// <summary>Gets a predicted picture header.</summary>
    private static ReadOnlySpan<byte> PredictedPicture => [0x00, 0x00, 0x01, 0x00, 0x00, 0x17, 0xFF, 0xFB, 0x80];

    /// <summary>Gets a bidirectional picture header.</summary>
    private static ReadOnlySpan<byte> BidirectionalPicture => [0x00, 0x00, 0x01, 0x00, 0x00, 0x1F, 0xFF, 0xFF, 0xF8];

    /// <summary>Gets a slice of one intra macroblock inside a predicted picture.</summary>
    private static ReadOnlySpan<byte> PredictedIntraSlice => [0x00, 0x00, 0x01, 0x01, 0x0A, 0x33, 0x4A, 0x52, 0x22, 0x00];

    /// <summary>Checks that the two fields of a frame in one packet give one frame.</summary>
    /// <param name="topFirst">Whether the top field is coded first.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_TwoFieldsInOnePacket_GivesOneFrame(bool topFirst)
    {
        using var decoder = CreateInterlaced();
        List<VideoFrame> output = [];
        decoder.Decode(Packet(topFirst ? Field(TopFieldExtension) : Field(BottomFieldExtension), topFirst ? Field(BottomFieldExtension) : Field(TopFieldExtension)), output);
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(output[0].Time).IsEqualTo(Time);
    }

    /// <summary>Checks that an intra field followed by a predicted field of the same frame gives one frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PredictedSecondField_GivesOneFrame()
    {
        using var decoder = CreateInterlaced();
        List<VideoFrame> output = [];
        decoder.Decode(Packet(Field(TopFieldExtension), [.. PredictedPicture, .. PredictedBottomFieldExtension, .. PredictedIntraSlice]), output);
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Checks that the two fields of a frame can arrive in two packets.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FieldsInTwoPackets_GiveOneFrameAfterTheSecond()
    {
        using var decoder = CreateInterlaced();
        List<VideoFrame> output = [];
        decoder.Decode(Packet(Field(TopFieldExtension)), output);
        await Assert.That(output.Count).IsEqualTo(0);
        decoder.Decode(Packet(Field(BottomFieldExtension)), output);
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a stream cannot end after the first field, and that a reset forgets the first field.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flush_AfterTheFirstField_ThrowsInvalidDataUnlessReset()
    {
        using var decoder = CreateInterlaced();
        List<VideoFrame> output = [];
        decoder.Decode(Packet(Field(TopFieldExtension)), output);
        await Assert.That(() => decoder.Flush(output)).Throws<InvalidDataException>();
        decoder.Reset();
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that fields that do not belong together, or extra pictures after a frame, are refused.</summary>
    /// <param name="shape">The shape of the bad packet.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FieldFault.SameStructureTwice)]
    [Arguments(FieldFault.DifferentTemporalReference)]
    [Arguments(FieldFault.BidirectionalSecondField)]
    [Arguments(FieldFault.ThreeFields)]
    [Arguments(FieldFault.FrameAfterFirstField)]
    [Arguments(FieldFault.NoSecondFieldSlices)]
    public async Task Decode_FieldsThatDoNotBelongTogether_ThrowsInvalidData(FieldFault shape)
    {
        using var decoder = CreateInterlaced();
        List<VideoFrame> output = [];
        var packet = BadPacket(shape);
        await Assert.That(() => decoder.Decode(packet, output)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that a first field left over from an earlier packet is refused when the next packet is not its other field.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FrameAfterAPendingField_ThrowsInvalidData()
    {
        using var decoder = CreateInterlaced();
        List<VideoFrame> output = [];
        decoder.Decode(Packet(Field(TopFieldExtension)), output);
        var frame = Packet([.. Picture, .. PictureExtension, .. Slice]);
        await Assert.That(() => decoder.Decode(frame, output)).Throws<InvalidDataException>();
        await Assert.That(() => decoder.Decode(Packet(Field(TopFieldExtension)), output)).Throws<InvalidDataException>();
    }

    /// <summary>Checks which tracks are refused when the reorder depth is asked for.</summary>
    /// <param name="damaged">Whether the configuration is damaged.</param>
    /// <param name="width">The track width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, Side)]
    [Arguments(true, Side)]
    [Arguments(false, 0)]
    public async Task ReorderDepth_UnreadableTrack_IsNegative(bool damaged, int width)
    {
        byte[] configuration = damaged ? [0x00, 0x00, 0x01, 0xB3, 0x01] : [];
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Mpeg2Video, 0, 0, 0, width, Side, configuration);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(damaged || width == 0 ? -1 : 1);
    }

    /// <summary>Makes the decoder of an interlaced sequence.</summary>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidOperationException">The decoder was not made.</exception>
    private static VideoDecoder CreateInterlaced()
    {
        byte[] configuration = [.. Sequence, .. InterlacedSequenceExtension];
        return VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.Mpeg2Video, 0, 0, 0, Side, Side, configuration))
            ?? throw new InvalidOperationException("The MPEG-2 video decoder is unavailable.");
    }

    /// <summary>Writes an intra field with its header and one slice.</summary>
    /// <param name="extension">The picture extension that names the field.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Field(ReadOnlySpan<byte> extension) => [.. Picture, .. extension, .. Slice];

    /// <summary>Joins pictures into one packet.</summary>
    /// <param name="parts">The pictures.</param>
    /// <returns>The packet.</returns>
    private static MediaPacket Packet(params byte[][] parts)
    {
        var bytes = parts.SelectMany(static part => part).ToArray();
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, Time, 0, true));
        return packet;
    }

    /// <summary>Makes a packet with the fault of a shape.</summary>
    /// <param name="shape">The shape of the fault.</param>
    /// <returns>The packet.</returns>
    private static MediaPacket BadPacket(FieldFault shape)
    {
        var top = Field(TopFieldExtension);
        return shape switch
        {
            FieldFault.SameStructureTwice => Packet(top, top),
            FieldFault.DifferentTemporalReference => Packet(top, [.. LaterPicture, .. BottomFieldExtension, .. Slice]),
            FieldFault.BidirectionalSecondField => Packet(top, [.. BidirectionalPicture, .. BottomFieldExtension, .. BidirectionalSlice]),
            FieldFault.ThreeFields => Packet(top, Field(BottomFieldExtension), top),
            FieldFault.FrameAfterFirstField => Packet(top, [.. Picture, .. PictureExtension, .. Slice]),
            _ => Packet(top, [.. Picture, .. BottomFieldExtension]),
        };
    }
}
