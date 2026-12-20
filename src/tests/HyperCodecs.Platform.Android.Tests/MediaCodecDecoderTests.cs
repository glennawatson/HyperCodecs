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

        var decoder = MediaCodecDecoder<NativeMethods>.TryCreate(track, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo(UnsupportedStep);
    }

    /// <summary>A track without a decoder configuration record is refused with the reason.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCreate_NoConfiguration_GivesTheReason()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File) with { Configuration = ReadOnlyMemory<byte>.Empty };

        var decoder = MediaCodecDecoder<NativeMethods>.TryCreate(track, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo(UnsupportedStep);
    }

    /// <summary>Checks format changes, packet conversion, timestamps, end of stream and reuse after a flush.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The simulated decoder could not start.</exception>
    [Test]
    public async Task Decode_DrainsAndResets()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File) with { Width = SimulatedMediaCodec.Side, Height = SimulatedMediaCodec.Side };
        using var decoder = MediaCodecDecoder<SimulatedMediaCodec>.TryCreate(track, out _) ?? throw new InvalidOperationException();
        var packet = new MediaPacket();
        CutLengthPacket.CopyTo(packet.Begin(0, CutLengthPacket.Length, 0, 0, true));
        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();

        const byte Oversized = 3;
        byte[] large = [0, 0, 0, Oversized, 1, 1, 1];
        large.CopyTo(packet.Begin(0, large.Length, 0, 0, true));
        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();

        byte[] unit = [0, 0, 0, 1, 1];
        unit.CopyTo(packet.Begin(0, unit.Length, 1, 0, true));
        var frames = new List<VideoFrame>();
        decoder.Decode(packet, frames);
        decoder.Flush(frames);
        var frame = frames.Single();
        await Assert.That(frame.Time).IsEqualTo(1);
        await Assert.That(frame.Y.AsSpan().SequenceEqual("abcd"u8)).IsTrue();
        await Assert.That(frame.U[0]).IsEqualTo((byte)'U');
        await Assert.That(frame.V[0]).IsEqualTo((byte)'V');
        frames.Clear();
        decoder.Decode(packet, frames);
        await Assert.That(frames).HasSingleItem();
    }

    /// <summary>Rejects malformed tracks before opening a decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCreate_RejectsMalformedTracks()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);
        const int MissingSetsLength = 5;
        MediaTrack[] invalid =
        [
            track with { Kind = MediaTrackKind.Audio },
            track with { Width = 0 },
            track with { Height = -1 },
            track with { Codec = MediaCodec.Mpeg2Video },
            track with { Configuration = ReadOnlyMemory<byte>.Empty },
            track with { Configuration = track.Configuration[..MissingSetsLength] },
        ];

        foreach (var candidate in invalid)
        {
            using var decoder = MediaCodecDecoder<SimulatedMediaCodec>.TryCreate(candidate, out var failure);
            await Assert.That(decoder).IsNull();
            await Assert.That(failure.Step).IsEqualTo(UnsupportedStep);
        }
    }

    /// <summary>Unavailable codecs and invalid dimensions fail without returning a decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCreate_RejectsInvalidFormat()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);
        await Assert.That(MediaCodecDecoder<SimulatedMediaCodec>.TryCreate(track, out var failure)).IsNull();
        await Assert.That(failure.Step).IsEqualTo("MediaCodec could not start");
        var hevc = VaTestStreams.VideoTrack(VaTestStreams.H265File);
        await Assert.That(MediaCodecDecoder<SimulatedMediaCodec>.TryCreate(hevc, out var unavailable)).IsNull();
        await Assert.That(unavailable.Step).IsEqualTo("MediaCodec could not be opened");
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
        using var decoder = MediaCodecDecoder<NativeMethods>.TryCreate(track, out var failure);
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
        using var decoder = MediaCodecDecoder<NativeMethods>.TryCreate(track, out _);
        if (decoder is null)
        {
            Skip.Test("This device has no hardware decoder for the clip.");
        }

        var packet = new MediaPacket();
        CutLengthPacket.CopyTo(packet.Begin(0, CutLengthPacket.Length, 0, 0, true));

        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();
    }
}
