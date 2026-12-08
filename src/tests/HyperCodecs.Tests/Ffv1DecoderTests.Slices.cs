// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Checks how the FFV1 decoder places slices in the grid, with slices whose headers the tests write.</summary>
public sealed partial class Ffv1DecoderTests
{
    /// <summary>The width of the pictures of the slice tests, whose two columns of slices meet on an even sample.</summary>
    private const int EvenWidth = 8;

    /// <summary>The width of the pictures whose two columns of slices meet on an odd sample.</summary>
    private const int OddWidth = 6;

    /// <summary>The height of the pictures of the slice tests.</summary>
    private const int SliceHeight = 4;

    /// <summary>The columns of the grid of the slice tests.</summary>
    private const int SliceColumns = 2;

    /// <summary>The subsampling exponent of half resolution chroma.</summary>
    private const int HalfResolution = 1;

    /// <summary>A quantization set number that the configuration does not have.</summary>
    private const int MissingSet = 1;

    /// <summary>A picture structure the format does not list.</summary>
    private const int UnlistedStructure = 4;

    /// <summary>Checks that a flush adds no frame and refuses a missing list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flush_AnyDecoder_AddsNothingAndRefusesAMissingList()
    {
        using var decoder = Create(new(), EvenWidth);
        var output = new List<VideoFrame>();
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(0);
        await Assert.That(() => decoder.Flush(TestArguments.Null<List<VideoFrame>>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that the reorder depth is zero for a track the decoder reads and negative for one it does not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReorderDepth_ReadableAndUnreadableTracks_GivesZeroOrNegative()
    {
        var readable = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, EvenWidth, SliceHeight, new Ffv1TestConfiguration().Build());
        var unsupported = readable with { Configuration = new Ffv1TestConfiguration { Version = SliceColumns }.Build() };
        var damaged = readable with { Configuration = new Ffv1TestConfiguration { Parity = SliceColumns }.Build() };
        var empty = readable with { Configuration = default };
        var wrongKind = readable with { Kind = MediaTrackKind.Audio };
        var wrongCodec = readable with { Codec = MediaCodec.H264 };
        await Assert.That(VideoDecoders.ReorderDepth(readable)).IsEqualTo(0);
        await Assert.That(VideoDecoders.ReorderDepth(unsupported)).IsEqualTo(-1);
        await Assert.That(VideoDecoders.ReorderDepth(damaged)).IsEqualTo(-1);
        await Assert.That(Ffv1Decoder.ReorderDepth(empty)).IsEqualTo(-1);
        await Assert.That(Ffv1Decoder.ReorderDepth(wrongKind)).IsEqualTo(-1);
        await Assert.That(Ffv1Decoder.ReorderDepth(wrongCodec)).IsEqualTo(-1);
    }

    /// <summary>Checks that a picture whose slices do not cover the grid is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SliceMissingFromTheGrid_ThrowsInvalidData()
    {
        using var decoder = Create(new() { Columns = SliceColumns }, EvenWidth);
        var packet = Ffv1TestSlice.Packet(new Ffv1TestSlice { Keyframe = true });
        await Assert.That(() => Decode(decoder, packet)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that two slices that cover the same cell are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SlicesOverlapping_ThrowsInvalidData()
    {
        using var decoder = Create(new() { Columns = SliceColumns }, EvenWidth);
        var packet = Ffv1TestSlice.Packet(new Ffv1TestSlice { Keyframe = true }, new Ffv1TestSlice());
        await Assert.That(() => Decode(decoder, packet)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that slice headers with a quantization set or a picture structure that does not exist are refused.</summary>
    /// <param name="luma">The quantization set of the luma plane.</param>
    /// <param name="chroma">The quantization set of the chroma planes.</param>
    /// <param name="structure">The picture structure.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MissingSet, 0, 0)]
    [Arguments(0, MissingSet, 0)]
    [Arguments(0, 0, UnlistedStructure)]
    public async Task Decode_SliceHeaderNamingSomethingMissing_ThrowsInvalidData(int luma, int chroma, int structure)
    {
        using var decoder = Create(new(), EvenWidth);
        var packet = Ffv1TestSlice.Packet(new Ffv1TestSlice { Keyframe = true, Luma = luma, Chroma = chroma, Structure = structure });
        await Assert.That(() => Decode(decoder, packet)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a slice that fills a grid of two cells in one rectangle is decoded, and that a later picture that is not a key picture must use the same rectangles.</summary>
    /// <param name="column">The first column of the slice of the second picture.</param>
    /// <param name="columns">The columns of the slice of the second picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(0, 1)]
    public async Task Decode_NonKeyPictureWithOtherRectangles_ThrowsInvalidData(int column, int columns)
    {
        using var decoder = Create(new() { Columns = SliceColumns, Intra = 0 }, EvenWidth);
        _ = Decode(decoder, Ffv1TestSlice.Packet(new Ffv1TestSlice { Keyframe = true, Columns = SliceColumns }));
        var other = Ffv1TestSlice.Packet(new Ffv1TestSlice { Keyframe = false, Column = column, Columns = columns });
        await Assert.That(() => Decode(decoder, other)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture with half resolution chroma decodes when its slices meet on an even sample, and is refused when they meet on an odd one.</summary>
    /// <param name="width">The width of the picture.</param>
    /// <param name="first">The column of the slice that is read first.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(OddWidth, 0)]
    [Arguments(OddWidth, 1)]
    public async Task Decode_ChromaSlicesMeetingOnAnOddSample_ThrowsInvalidData(int width, int first)
    {
        var fields = new Ffv1TestConfiguration { Columns = SliceColumns, Chroma = true, Horizontal = HalfResolution, Vertical = HalfResolution };
        using var decoder = Create(fields, width);
        var packet = Ffv1TestSlice.Packet(new Ffv1TestSlice { Keyframe = true, Column = first }, new Ffv1TestSlice { Column = 1 - first });
        await Assert.That(() => Decode(decoder, packet)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture with half resolution chroma decodes when its slices meet on an even sample.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ChromaSlicesMeetingOnAnEvenSample_GivesAPicture()
    {
        var fields = new Ffv1TestConfiguration { Columns = SliceColumns, Chroma = true, Horizontal = HalfResolution, Vertical = HalfResolution };
        using var decoder = Create(fields, EvenWidth);
        var frames = Decode(decoder, Ffv1TestSlice.Packet(new Ffv1TestSlice { Keyframe = true }, new Ffv1TestSlice { Column = 1 }));
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(frames[0].Width).IsEqualTo(EvenWidth);
    }

    /// <summary>Makes a decoder from the fields of a configuration record.</summary>
    /// <param name="fields">The fields.</param>
    /// <param name="width">The width of the pictures.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidDataException">The decoder did not open.</exception>
    private static Ffv1Decoder Create(Ffv1TestConfiguration fields, int width) =>
        Ffv1Decoder.Create(new(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, width, SliceHeight, fields.Build())) ?? throw new InvalidDataException(TrackOpenError);

    /// <summary>Decodes one packet that is a key picture.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="data">The packet bytes.</param>
    /// <returns>The pictures.</returns>
    private static List<VideoFrame> Decode(Ffv1Decoder decoder, byte[] data)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        List<VideoFrame> frames = [];
        decoder.Decode(packet, frames);
        return frames;
    }
}
