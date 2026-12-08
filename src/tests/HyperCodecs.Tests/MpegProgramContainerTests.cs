// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Containers.MpegProgram;

namespace HyperCodecs.Tests;

/// <summary>Checks the MPEG program stream container against FFmpeg's reading of its files, and its decoding, seeking and lifetime.</summary>
public sealed class MpegProgramContainerTests
{
    /// <summary>The folder next to the test assembly that holds the fixtures.</summary>
    private const string FixtureFolder = "Fixtures";

    /// <summary>The fixture of MPEG-1 video and layer 2 sound in MPEG-1 packs, with a key frame every six pictures at 25 pictures a second.</summary>
    private const string Mpeg1Fixture = "ps-mpeg1-mp2";

    /// <summary>The fixture of MPEG-2 video and layer 3 sound in MPEG-2 packs.</summary>
    private const string Mpeg2Mp3Fixture = "ps-mpeg2-mp3";

    /// <summary>The fixture of H.264 video and layer 2 sound; its video has no map entry and no B pictures.</summary>
    private const string H264Fixture = "ps-h264-mp2";

    /// <summary>The fixture of MPEG-2 video and AC-3 sound, which the reader leaves out.</summary>
    private const string Ac3Fixture = "ps-mpeg2-ac3";

    /// <summary>The fixture of MPEG-2 video and DVD linear PCM sound.</summary>
    private const string LinearPcmFixture = "ps-mpeg2-lpcm";

    /// <summary>
    /// The largest difference allowed between FFmpeg's times and the reader's. FFmpeg steps sound times by whole 90 kHz ticks, which
    /// drifts from the exact frame period by under a millisecond over a second of sound.
    /// </summary>
    private const double TimeTolerance = 1e-3;

    /// <summary>A little less than the fixtures play.</summary>
    private const double ShortestFixtureSeconds = 0.9;

    /// <summary>A little less than the linear PCM fixture plays.</summary>
    private const double ShortestLinearPcmFixtureSeconds = 0.3;

    /// <summary>The first packet of a file starts before this time: the audio and the first picture start within a frame of each other.</summary>
    private const double FirstPacketBefore = 0.05;

    /// <summary>The tracks of a file whose video and sound are both read.</summary>
    private const int TracksWithSound = 2;

    /// <summary>The fixtures' picture width.</summary>
    private const int FixtureWidth = 64;

    /// <summary>The fixtures' picture height.</summary>
    private const int FixtureHeight = 48;

    /// <summary>The sample rate of the MPEG audio fixtures.</summary>
    private const int MpegAudioSampleRate = 44_100;

    /// <summary>The sample rate of the linear PCM fixture.</summary>
    private const int LinearPcmSampleRate = 48_000;

    /// <summary>The bits in a sample of the linear PCM fixture.</summary>
    private const int LinearPcmBits = 16;

    /// <summary>A little less than a second of the MP3 fixture's sound, which decoding must give.</summary>
    private const int LeastDecodedSamples = 44_000;

    /// <summary>The time the seek test seeks to.</summary>
    private const double SeekTarget = 0.5;

    /// <summary>The second key frame of the MPEG-1 fixture, six pictures in, is shown after this time.</summary>
    private const double SecondKeyAfter = 0.2;

    /// <summary>The prefix of the SHA-256 file that FFmpeg's hash muxer writes.</summary>
    private const string HashPrefix = "SHA256=";

    /// <summary>Checks that every packet FFmpeg reads from each file is read with the same stream, time, length, key flag and bytes.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <param name="tracks">The tracks the packet list covers.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [Test]
    [Arguments(Mpeg1Fixture, 2)]
    [Arguments(Mpeg2Mp3Fixture, 2)]
    [Arguments(H264Fixture, 2)]
    [Arguments(Ac3Fixture, 1)]
    [Arguments(LinearPcmFixture, 1)]
    public async Task ReadPacket_FfmpegFile_MatchesFfmpegPacketForPacket(string name, int tracks)
    {
        using var container = MediaContainers.Open(PathOf(name)) ?? throw new InvalidDataException($"{name} did not open.");
        await FfmpegPacketList.AssertMatchesAsync(container, Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.packets"), TimeTolerance, tracks);
    }

    /// <summary>Checks that each file's pictures decode to FFmpeg's, sample for sample.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mpeg1Fixture)]
    [Arguments(Mpeg2Mp3Fixture)]
    [Arguments(H264Fixture)]
    [Arguments(Ac3Fixture)]
    [Arguments(LinearPcmFixture)]
    public Task Pictures_FfmpegFile_MatchTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name, ".mpg");

    /// <summary>Checks the codecs, sizes and sound formats of FFmpeg's files.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <param name="video">The video codec.</param>
    /// <param name="sound">The sound codec of the second track, or <see langword="null"/> for a file whose sound is not read.</param>
    /// <param name="sampleRate">The sound's sample rate.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mpeg1Fixture, MediaCodec.Mpeg1Video, MediaCodec.Mp2, MpegAudioSampleRate)]
    [Arguments(Mpeg2Mp3Fixture, MediaCodec.Mpeg2Video, MediaCodec.Mp3, MpegAudioSampleRate)]
    [Arguments(H264Fixture, MediaCodec.H264, MediaCodec.Mp2, MpegAudioSampleRate)]
    [Arguments(Ac3Fixture, MediaCodec.Mpeg2Video, null, 0)]
    [Arguments(LinearPcmFixture, MediaCodec.Mpeg2Video, MediaCodec.Pcm, LinearPcmSampleRate)]
    public async Task Open_FfmpegFile_NamesTheTracks(string name, MediaCodec video, MediaCodec? sound, int sampleRate)
    {
        using var container = MediaContainers.Open(PathOf(name));
        await Assert.That(Required.Value(container).Tracks[0].Kind).IsEqualTo(MediaTrackKind.Video);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(video);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(FixtureWidth);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(FixtureHeight);
        await Assert.That(container.Duration.TotalSeconds).IsGreaterThan(name == LinearPcmFixture ? ShortestLinearPcmFixtureSeconds : ShortestFixtureSeconds);
        if (sound is not { } codec)
        {
            await Assert.That(container.Tracks.Count).IsEqualTo(1);
            return;
        }

        await Assert.That(container.Tracks.Count).IsEqualTo(TracksWithSound);
        await Assert.That(container.Tracks[1].Kind).IsEqualTo(MediaTrackKind.Audio);
        await Assert.That(container.Tracks[1].Codec).IsEqualTo(codec);
        await Assert.That(container.Tracks[1].SampleRate).IsEqualTo(sampleRate);
        await Assert.That(container.Tracks[1].Channels).IsEqualTo(1);
    }

    /// <summary>Checks that the layer 3 sound decodes with the library's decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Mp3Sound_Decodes()
    {
        using var container = Required.Value(MediaContainers.Open(PathOf(Mpeg2Mp3Fixture)));
        using var sound = Required.Value(AudioDecoders.Create(container.Tracks[1]));
        var samples = new PcmBuffer();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == 1)
            {
                sound.Decode(packet, samples);
            }
        }

        await Assert.That(samples.Count).IsGreaterThan(LeastDecodedSamples);
    }

    /// <summary>Checks that linear PCM packets hold the samples FFmpeg decodes, as 16-bit little-endian numbers, and that they decode.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LinearPcm_GivesFfmpegsSamples()
    {
        using var container = Required.Value(MediaContainers.Open(PathOf(LinearPcmFixture)));
        await Assert.That(container.Tracks[1].BitsPerSample).IsEqualTo(LinearPcmBits);
        using var sound = Required.Value(AudioDecoders.Create(container.Tracks[1]));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var samples = new PcmBuffer();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != 1)
            {
                continue;
            }

            hash.AppendData(packet.Data);
            sound.Decode(packet, samples);
        }

        var expected = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{LinearPcmFixture}.pcm.sha256"))).Trim()[HashPrefix.Length..];
        await Assert.That(Convert.ToHexStringLower(hash.GetHashAndReset())).IsEqualTo(expected);
        await Assert.That(samples.Count).IsGreaterThan(0);
    }

    /// <summary>Checks that a seek lands on the last video key frame at or before the target, and a seek to the start lands on the first packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_InsideTheFile_LandsOnAKeyFrameAtOrBefore()
    {
        using var container = Required.Value(MediaContainers.Open(PathOf(Mpeg1Fixture)));
        var packet = new MediaPacket();
        await Assert.That(container.Seek(TimeSpan.FromSeconds(SeekTarget))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(packet.Time).IsLessThanOrEqualTo(SeekTarget);
        await Assert.That(packet.Time).IsGreaterThan(SecondKeyAfter);
        await Assert.That(container.Seek(TimeSpan.Zero)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsLessThan(FirstPacketBefore);
    }

    /// <summary>Checks that a disposed container refuses to read, and that disposing twice is harmless.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_Twice_ThenReadThrows()
    {
        var container = Required.Value(MediaContainers.Open(PathOf(Mpeg1Fixture)));
        var packet = new MediaPacket();
        container.Dispose();
        container.Dispose();
        await Assert.That(() => container.ReadPacket(packet)).Throws<ObjectDisposedException>();
        await Assert.That(() => container.Seek(TimeSpan.Zero)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks that a stream that cannot seek is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_StreamThatCannotSeek_IsNull()
    {
        await using var stream = new BigTiffEncoderTestsSequentialPixelStream(await File.ReadAllBytesAsync(PathOf(Mpeg1Fixture)));
        await Assert.That(MpegProgramContainer.TryOpen(stream)).IsNull();
    }

    /// <summary>Gets the path of a fixture.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>The path.</returns>
    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.mpg");
}
