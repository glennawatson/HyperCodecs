// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.MediaFoundation;

namespace HyperCodecs.Tests;

/// <summary>Checks the Media Foundation decoder against a transform made in test code, so each answer a transform can give is reached on any Windows or Wine machine.</summary>
public sealed class MediaFoundationDecoderTests
{
    /// <summary>The number of columns added to each row of the pictures the fake transform gives.</summary>
    private const int StridePadding = 16;

    /// <summary>The HRESULT the fake transform gives for a refusal.</summary>
    private const int Refused = unchecked((int)0xC00D6D60);

    /// <summary>The HRESULT that says the transform wants its pictures read before it takes more.</summary>
    private const int NotAccepting = unchecked((int)0xC00D36B5);

    /// <summary>The HRESULT that says the transform changed its output.</summary>
    private const int StreamChange = unchecked((int)0xC00D6D61);

    /// <summary>The number of 100 nanosecond units in a second.</summary>
    private const long TicksPerSecond = 10_000_000;

    /// <summary>The time the fake transform puts on its picture, in seconds.</summary>
    private const double PictureSeconds = 3;

    /// <summary>The number of packets the transform is given in the first test that decodes.</summary>
    private const int TwoPackets = 2;

    /// <summary>The length of the packet made of lengths that do not fit.</summary>
    private const int BadPacketLength = 8;

    /// <summary>Three, the numerator of the share of a picture's bytes that are in an NV12 picture.</summary>
    private const int ChromaShare = 3;

    /// <summary>Two, the denominator of the share of a picture's bytes that are in an NV12 picture.</summary>
    private const int ChromaDivisor = 2;

    /// <summary>The byte value of the picture the fake transform gives.</summary>
    private const byte PictureByte = 0x7F;

    /// <summary>A track that is not video, has no size, has no known coding or has no configuration is refused before Media Foundation is asked.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryCreate_TrackMediaFoundationCannotBeGiven_GivesTheReason()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);
        var refused = new List<MediaTrack>
        {
            track with { Kind = MediaTrackKind.Audio },
            track with { Width = 0 },
            track with { Height = 0 },
            track with { Codec = MediaCodec.Av1 },
            track with { Configuration = default },
        };

        foreach (var candidate in refused)
        {
            using var fake = new FakeMediaTransform();
            var decoder = MediaFoundationDecoder.TryCreate(candidate, Open(fake).Open, out var failure);

            await Assert.That(decoder).IsNull();
            await Assert.That(failure.Step).IsEqualTo("The track is not one Media Foundation can be given");
        }
    }

    /// <summary>A transform that cannot be opened gives its reason and no decoder.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryCreate_TransformCannotBeOpened_GivesTheTransformsReason()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);
        using var fake = Geometry(track);
        fake.InputTypeResult = Refused;

        var decoder = MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure).IsEqualTo(new("The decoder did not accept the picture type", Refused));
    }

    /// <summary>A picture size too big for memory makes no output sample, so no decoder is made and the transform is let go.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryCreate_OutputSampleTooBig_GivesTheReason()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);
        using var fake = Geometry(track);
        fake.StreamInfoSize = 0;
        fake.CurrentStride = int.MaxValue;

        var decoder = MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo("The output sample could not be made");
        await Assert.That(fake.ReleaseCount).IsEqualTo(1);
    }

    /// <summary>A picture the transform gives is copied into a frame with the packet's time, and later packets do not repeat the parameter sets.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_TransformGivesAPicture_AddsAFrame()
    {
        var (track, packet) = Packet(isKey: true, time: 2.5);
        using var fake = Geometry(track);
        fake.OutputSteps.Enqueue(FakeOutputStep.Give(Picture(track), (long)(PictureSeconds * TicksPerSecond)));
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));
        var output = new List<VideoFrame>();

        decoder.Decode(packet, output);
        decoder.Decode(packet, output);

        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(output[0].Time).IsEqualTo(PictureSeconds);
        await Assert.That(output[0].Width).IsEqualTo(track.Width);
        await Assert.That(output[0].Height).IsEqualTo(track.Height);
        await Assert.That(fake.InputCount).IsEqualTo(TwoPackets);
        await Assert.That(fake.OutputRequestsWereWellFormed).IsTrue();
    }

    /// <summary>A transform that wants its pictures read first is drained, then given the packet again.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_TransformNotAccepting_DrainsThenSubmitsAgain()
    {
        var (track, packet) = Packet(isKey: true, time: 0);
        using var fake = Geometry(track);
        fake.InputResults.Enqueue(NotAccepting);
        fake.OutputSteps.Enqueue(FakeOutputStep.Give(Picture(track), 0));
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));
        var output = new List<VideoFrame>();

        decoder.Decode(packet, output);

        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(fake.InputCount).IsEqualTo(TwoPackets);
    }

    /// <summary>A transform that refuses a packet, even after being drained, throws.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_TransformRefusesThePacket_Throws()
    {
        var (track, packet) = Packet(isKey: true, time: 0);
        using var fake = Geometry(track);
        fake.InputResults.Enqueue(Refused);
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));

        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();
    }

    /// <summary>A packet whose lengths do not fit its bytes throws before the transform is given anything.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_PacketWithBadLengths_Throws()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);
        using var fake = Geometry(track);
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));
        var packet = new MediaPacket();
        packet.Begin(0, BadPacketLength, 0, 0, true).Fill(byte.MaxValue);

        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();
        await Assert.That(fake.InputCount).IsEqualTo(0);
    }

    /// <summary>An error from the transform when a picture is asked for throws.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_TransformFailsToDecode_Throws()
    {
        var (track, packet) = Packet(isKey: true, time: 0);
        using var fake = Geometry(track);
        fake.OutputSteps.Enqueue(FakeOutputStep.Answer(Refused));
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));

        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();
    }

    /// <summary>A change of output the transform announces is followed, and decoding goes on with the new output.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_StreamChange_ContinuesWithTheNewOutput()
    {
        var (track, packet) = Packet(isKey: true, time: 0);
        using var fake = Geometry(track);
        fake.OutputSubtypes.Insert(0, MediaFoundationIdentifiers.HevcSubtype);
        fake.OutputSteps.Enqueue(FakeOutputStep.Answer(StreamChange));
        fake.OutputSteps.Enqueue(FakeOutputStep.Give(Picture(track), 0));
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));
        var output = new List<VideoFrame>();

        decoder.Decode(packet, output);

        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>A change of output to a form with no NV12 type, or one that cannot get an output sample, throws.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_StreamChangeToUnreadableOutput_Throws()
    {
        var (track, packet) = Packet(isKey: true, time: 0);
        using var noType = Geometry(track);
        using var tooBig = Geometry(track);
        using var first = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(noType).Open, out _));
        using var second = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(tooBig).Open, out _));
        noType.OutputSubtypes.Clear();
        noType.OutputSteps.Enqueue(FakeOutputStep.Answer(StreamChange));
        tooBig.StreamInfoSize = 0;
        tooBig.CurrentStride = int.MaxValue;
        tooBig.OutputSteps.Enqueue(FakeOutputStep.Answer(StreamChange));

        await Assert.That(() => first.Decode(packet, [])).Throws<InvalidDataException>();
        await Assert.That(() => second.Decode(packet, [])).Throws<InvalidDataException>();
    }

    /// <summary>A picture whose sample holds no buffer cannot be read, so decoding throws.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_SampleWithoutABuffer_Throws()
    {
        var (track, packet) = Packet(isKey: true, time: 0);
        using var fake = Geometry(track);
        fake.OutputSteps.Enqueue(FakeOutputStep.Strip());
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));

        await Assert.That(() => decoder.Decode(packet, [])).Throws<InvalidDataException>();
    }

    /// <summary>Flushing asks the transform to give what it holds and collects it; resetting throws the held pictures away and makes the next packet carry the parameter sets.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FlushAndReset_SendTheMessagesAndCollectThePictures()
    {
        var (track, packet) = Packet(isKey: false, time: 0);
        using var fake = Geometry(track);
        fake.OutputSteps.Enqueue(FakeOutputStep.Give(Picture(track), 0));
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));
        var output = new List<VideoFrame>();

        decoder.Flush(output);
        decoder.Reset();
        decoder.Decode(packet, output);

        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(fake.Messages.Contains(VideoTransform.MessageDrain)).IsTrue();
        await Assert.That(fake.Messages.Contains(VideoTransform.MessageFlush)).IsTrue();
    }

    /// <summary>A missing packet or output list is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Methods_NullArguments_Throw()
    {
        var (track, packet) = Packet(isKey: true, time: 0);
        using var fake = Geometry(track);
        using var decoder = Required.Value(MediaFoundationDecoder.TryCreate(track, Open(fake).Open, out _));

        await Assert.That(() => MediaFoundationDecoder.TryCreate(null!, Open(fake).Open, out _)).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(packet, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Flush(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Makes a fake transform that gives pictures the size of the track, with extra columns on each row.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The fake transform.</returns>
    private static FakeMediaTransform Geometry(MediaTrack track) => new()
    {
        CurrentWidth = track.Width,
        CurrentHeight = track.Height,
        CurrentStride = track.Width + StridePadding,
        StreamInfoSize = (uint)(PictureLength(track)),
        OutputSubtypes = { MediaFoundationIdentifiers.Nv12Subtype },
    };

    /// <summary>Works out the number of bytes of a picture of the fake transform.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The number of bytes.</returns>
    private static int PictureLength(MediaTrack track) => (track.Width + StridePadding) * track.Height * ChromaShare / ChromaDivisor;

    /// <summary>Makes the bytes of a picture of the fake transform.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Picture(MediaTrack track)
    {
        var picture = new byte[PictureLength(track)];
        Array.Fill(picture, PictureByte);
        return picture;
    }

    /// <summary>Makes a track and a packet of one made-up coded picture.</summary>
    /// <param name="isKey">Whether the packet is a key picture.</param>
    /// <param name="time">The time of the packet in seconds.</param>
    /// <returns>The track and the packet.</returns>
    private static (MediaTrack Track, MediaPacket Packet) Packet(bool isKey, double time)
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);
        var data = VaTestStreams.ParameterSetPacket(track, [0x65, 0x88]);
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, time, 0, isKey));
        return (track, packet);
    }

    /// <summary>Makes the opener that gives a decoder the fake transform.</summary>
    /// <param name="fake">The fake transform.</param>
    /// <returns>The opener.</returns>
    private static FakeOpener Open(FakeMediaTransform fake) => new(fake);

    /// <summary>Gives a decoder the fake transform in place of one Windows lists.</summary>
    /// <param name="fake">The fake transform.</param>
    private sealed class FakeOpener(FakeMediaTransform fake)
    {
        /// <summary>The version of Media Foundation the code under test was written for.</summary>
        private const uint Version = 0x0002_0070;

        /// <summary>Wraps the fake transform for the coding and size.</summary>
        /// <param name="subtype">The coding.</param>
        /// <param name="width">The width of the pictures.</param>
        /// <param name="height">The height of the pictures.</param>
        /// <param name="failure">Receives why the transform was refused.</param>
        /// <returns>The transform, or <see langword="null"/>.</returns>
        internal VideoTransform? Open(Guid subtype, int width, int height, out DecoderFailure failure)
        {
            _ = NativeMethods.MediaFoundationStartup(Version, 0);
            unsafe
            {
                return VideoTransform.Wrap(new(fake.Pointer), subtype, width, height, out failure);
            }
        }
    }
}
#endif
