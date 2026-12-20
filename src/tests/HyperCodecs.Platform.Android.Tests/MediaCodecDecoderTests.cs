// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.AndroidMedia;
using TUnit.Core.Enums;

namespace HyperCodecs.Tests;

/// <summary>Checks the MediaCodec decoder refuses tracks it cannot be given and decodes the fixtures when the device has a hardware decoder.</summary>
public sealed class MediaCodecDecoderTests
{
    /// <summary>The step reported for a track MediaCodec cannot be given.</summary>
    private const string UnsupportedStep = "The track is not one MediaCodec can be given";

    /// <summary>The bytes the unit of the cut packet claims.</summary>
    private const byte ClaimedBytes = 9;

    /// <summary>Gets a packet whose one unit claims more bytes than it holds.</summary>
    private static ReadOnlySpan<byte> CutLengthPacket => [0, 0, 0, ClaimedBytes, 1];

    /// <summary>A coding other than H.264 and H.265 is refused with the reason.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCreate_CodingMediaCodecIsNotGiven_GivesTheReason()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File) with { Codec = MediaCodec.Mpeg2Video };

        var decoder = MediaCodecDecoder.TryCreate(track, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo(UnsupportedStep);
    }

    /// <summary>A track without a decoder configuration record is refused with the reason.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCreate_NoConfiguration_GivesTheReason()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File) with { Configuration = ReadOnlyMemory<byte>.Empty };

        var decoder = MediaCodecDecoder.TryCreate(track, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo(UnsupportedStep);
    }

    /// <summary>Every picture of the H.264 and H.265 fixtures decodes to a whole frame of the track's size, or the device has no hardware decoder and the test skips.</summary>
    /// <param name="file">The fixture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(VaTestStreams.H264File)]
    [Arguments(VaTestStreams.H265File)]
    [RunOn(OS.Android)]
    public async Task Decode_Fixture_GivesFramesOfTheTrackSize(string file)
    {
        var track = VaTestStreams.VideoTrack(file);
        using var decoder = MediaCodecDecoder.TryCreate(track, out var failure);
        if (decoder is null)
        {
            Skip.Test($"This device has no hardware decoder for the clip: {failure.Step}.");
        }

        var frames = VaTestStreams.DecodeAll(file, decoder);

        await Assert.That(frames.Count).IsGreaterThan(0);
        await Assert.That(frames.TrueForAll(frame => frame.Width == track.Width && frame.Height == track.Height)).IsTrue();
        decoder.Reset();
    }

    /// <summary>A packet whose length runs past its end is refused as invalid data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [RunOn(OS.Android)]
    public async Task Decode_PacketWithACutLength_IsRefused()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);
        using var decoder = MediaCodecDecoder.TryCreate(track, out _);
        if (decoder is null)
        {
            Skip.Test("This device has no hardware decoder for the clip.");
        }

        var packet = new MediaPacket();
        CutLengthPacket.CopyTo(packet.Begin(0, CutLengthPacket.Length, 0, 0, true));

        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();
    }
}
