// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Tests;

/// <summary>Checks the MPEG transport stream container against FFmpeg's reading of its files, and its decoding, seeking and lifetime.</summary>
public sealed class MpegTsContainerTests
{
    /// <summary>The folder next to the test assembly that holds the fixtures.</summary>
    private const string FixtureFolder = "Fixtures";

    /// <summary>The fixture of MPEG-1 video alone, with a key frame every six pictures at 25 pictures a second.</summary>
    private const string Mpeg1Fixture = "ts-mpeg1";

    /// <summary>
    /// The largest difference allowed between FFmpeg's times and the reader's. FFmpeg steps AAC times by whole 90 kHz ticks, which
    /// drifts from the exact frame period by under a millisecond over a second of sound.
    /// </summary>
    private const double TimeTolerance = 1e-3;

    /// <summary>A little less than the fixtures play.</summary>
    private const double ShortestFixtureSeconds = 0.9;

    /// <summary>The fixtures' picture width.</summary>
    private const int FixtureWidth = 64;

    /// <summary>The fixtures' picture height.</summary>
    private const int FixtureHeight = 48;

    /// <summary>The fixtures' sound sample rate.</summary>
    private const int FixtureSampleRate = 44_100;

    /// <summary>A little less than a second of the fixtures' sound, which decoding must give.</summary>
    private const int LeastDecodedSamples = 44_000;

    /// <summary>The time the seek test seeks to.</summary>
    private const double SeekTarget = 0.5;

    /// <summary>The second key frame of the MPEG-1 fixture, six pictures in, is shown after this time.</summary>
    private const double SecondKeyAfter = 0.2;

    /// <summary>Checks that every packet FFmpeg reads from each file is read with the same stream, time, length, key flag and bytes.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [Test]
    [Arguments("ts-h264-aac")]
    [Arguments("ts-mpeg2-mp3")]
    [Arguments(Mpeg1Fixture)]
    public async Task ReadPacket_FfmpegFile_MatchesFfmpegPacketForPacket(string name)
    {
        using var container = MediaContainers.Open(PathOf(name)) ?? throw new InvalidDataException($"{name} did not open.");
        await FfmpegPacketList.AssertMatchesAsync(container, Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.packets"), TimeTolerance);
    }

    /// <summary>Checks that each file's pictures decode to FFmpeg's, sample for sample.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ts-h264-aac")]
    [Arguments("ts-mpeg2-mp3")]
    [Arguments(Mpeg1Fixture)]
    public Task Pictures_FfmpegFile_MatchTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name, ".ts");

    /// <summary>Checks the codecs, sizes and sound formats of FFmpeg's files.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <param name="video">The video codec.</param>
    /// <param name="sound">The sound codec, or <see cref="MediaCodec.Unknown"/> for a file without sound.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ts-h264-aac", MediaCodec.H264, MediaCodec.Aac)]
    [Arguments("ts-mpeg2-mp3", MediaCodec.Mpeg2Video, MediaCodec.Mp3)]
    [Arguments(Mpeg1Fixture, MediaCodec.Mpeg1Video, MediaCodec.Unknown)]
    public async Task Open_FfmpegFile_NamesTheCodecs(string name, MediaCodec video, MediaCodec sound)
    {
        using var container = MediaContainers.Open(PathOf(name));
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(video);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(FixtureWidth);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(FixtureHeight);
        await Assert.That(container.Duration.TotalSeconds).IsGreaterThan(ShortestFixtureSeconds);
        if (sound == MediaCodec.Unknown)
        {
            await Assert.That(container.Tracks.Count).IsEqualTo(1);
            return;
        }

        await Assert.That(container.Tracks[1].Codec).IsEqualTo(sound);
        await Assert.That(container.Tracks[1].SampleRate).IsEqualTo(FixtureSampleRate);
        await Assert.That(container.Tracks[1].Channels).IsEqualTo(1);
    }

    /// <summary>Checks that the sound of each file decodes with the library's decoders.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ts-h264-aac")]
    [Arguments("ts-mpeg2-mp3")]
    public async Task Decode_FfmpegFile_SoundDecodes(string name)
    {
        using var container = Required.Value(MediaContainers.Open(PathOf(name)));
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
        await Assert.That(packet.Time).IsEqualTo(0);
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
        await Assert.That(MpegTsContainer.TryOpen(stream)).IsNull();
    }

    /// <summary>Gets the path of a fixture.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>The path.</returns>
    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.ts");
}
