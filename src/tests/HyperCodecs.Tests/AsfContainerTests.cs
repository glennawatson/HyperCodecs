// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.Asf;

namespace HyperCodecs.Tests;

/// <summary>Checks the ASF container against FFmpeg's reading of its files, and its decoding, seeking and lifetime.</summary>
public sealed class AsfContainerTests
{
    /// <summary>The folder next to the test assembly that holds the fixtures.</summary>
    private const string FixtureFolder = "Fixtures";

    /// <summary>The fixture of H.264 pictures with MP3 sound.</summary>
    private const string H264Fixture = "asf-h264-mp3";

    /// <summary>The fixture of Motion JPEG pictures with uncompressed sound.</summary>
    private const string MotionJpegFixture = "asf-mjpeg-pcm";

    /// <summary>The fixture of MPEG-4 pictures, which this library does not decode, with MP3 sound.</summary>
    private const string Mpeg4Fixture = "asf-mpeg4-mp3";

    /// <summary>The fixture of MPEG-2 pictures with MP3 sound.</summary>
    private const string Mpeg2Fixture = "asf-mpeg2-mp3";

    /// <summary>The fixture written with 512 byte packets, so pictures span packets and packets hold several payloads.</summary>
    private const string SmallPacketsFixture = "asf-small-packets";

    /// <summary>The largest difference allowed between FFmpeg's times and the reader's, in seconds.</summary>
    private const double TimeTolerance = 1e-3;

    /// <summary>The tracks of every fixture: pictures, then sound.</summary>
    private const int FixtureTracks = 2;

    /// <summary>The pictures in every fixture: a second at 25 pictures a second.</summary>
    private const int PictureCount = 25;

    /// <summary>The fixtures' picture width.</summary>
    private const int FixtureWidth = 64;

    /// <summary>The fixtures' picture height.</summary>
    private const int FixtureHeight = 48;

    /// <summary>The sample rate of the MP3 sound.</summary>
    private const int Mp3SampleRate = 44_100;

    /// <summary>The sample rate of the uncompressed sound.</summary>
    private const int PcmSampleRate = 8000;

    /// <summary>The bits in a sample of the uncompressed sound.</summary>
    private const int PcmBits = 16;

    /// <summary>A little less than a second of MP3 sound, which decoding must give.</summary>
    private const int LeastDecodedSamples = 44_000;

    /// <summary>The seconds the seek tests seek to.</summary>
    private const double SeekTarget = 0.5;

    /// <summary>The key frames are six pictures, 0.24 seconds, apart.</summary>
    private const double KeyFrameInterval = 0.24;

    /// <summary>The bytes of the data object before its first packet.</summary>
    private const int DataObjectPrefix = 50;

    /// <summary>The bytes of a packet of the small packets fixture.</summary>
    private const int SmallPacketSize = 512;

    /// <summary>Checks that every packet FFmpeg reads from each file is read with the same stream, time, length, key flag and bytes.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [Test]
    [Arguments(H264Fixture)]
    [Arguments(MotionJpegFixture)]
    [Arguments(Mpeg4Fixture)]
    [Arguments(Mpeg2Fixture)]
    [Arguments(SmallPacketsFixture)]
    public async Task ReadPacket_FfmpegFile_MatchesFfmpegPacketForPacket(string name)
    {
        using var container = MediaContainers.Open(PathOf(name)) ?? throw new InvalidDataException($"{name} did not open.");
        await FfmpegPacketList.AssertMatchesAsync(container, Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.packets"), TimeTolerance);
    }

    /// <summary>Checks that the H.264 pictures match FFmpeg's, sample for sample.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Pictures_H264File_MatchTheReferenceSampleForSample() => VideoFixtures.AssertPicturesMatchAsync(H264Fixture, ".asf");

    /// <summary>Checks that the pictures of the MPEG-2 and Motion JPEG files decode, one for each picture the file holds.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mpeg2Fixture)]
    [Arguments(MotionJpegFixture)]
    public async Task Decode_FfmpegFile_PicturesDecode(string name)
    {
        using var container = Required.Value(MediaContainers.Open(PathOf(name)));
        using var decoder = Required.Value(VideoDecoders.Create(container.Tracks[0]));
        var frames = new List<VideoFrame>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == 0)
            {
                decoder.Decode(packet, frames);
            }
        }

        decoder.Flush(frames);
        await Assert.That(frames.Count).IsEqualTo(PictureCount);
    }

    /// <summary>Checks the codecs, sizes, sound formats and durations of FFmpeg's files.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <param name="video">The picture codec.</param>
    /// <param name="sound">The sound codec.</param>
    /// <param name="seconds">The play duration less the preroll that the file properties give.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(H264Fixture, MediaCodec.H264, MediaCodec.Mp3, 1.025)]
    [Arguments(MotionJpegFixture, MediaCodec.MotionJpeg, MediaCodec.Pcm, 1.0)]
    [Arguments(Mpeg4Fixture, MediaCodec.Mpeg4Visual, MediaCodec.Mp3, 1.025)]
    [Arguments(Mpeg2Fixture, MediaCodec.Mpeg2Video, MediaCodec.Mp3, 1.04)]
    public async Task Open_FfmpegFile_NamesTheCodecs(string name, MediaCodec video, MediaCodec sound, double seconds)
    {
        using var container = MediaContainers.Open(PathOf(name));
        await Assert.That(Required.Value(container).Tracks.Count).IsEqualTo(FixtureTracks);
        await Assert.That(container.Tracks[0].Kind).IsEqualTo(MediaTrackKind.Video);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(video);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(FixtureWidth);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(FixtureHeight);
        await Assert.That(container.Tracks[1].Kind).IsEqualTo(MediaTrackKind.Audio);
        await Assert.That(container.Tracks[1].Codec).IsEqualTo(sound);
        await Assert.That(container.Tracks[1].SampleRate).IsEqualTo(sound == MediaCodec.Pcm ? PcmSampleRate : Mp3SampleRate);
        await Assert.That(container.Tracks[1].Channels).IsEqualTo(1);
        await Assert.That(container.Tracks[1].BitsPerSample).IsEqualTo(sound == MediaCodec.Pcm ? PcmBits : 0);
        await Assert.That(container.Duration.TotalSeconds).IsEqualTo(seconds).Within(TimeTolerance);
    }

    /// <summary>Checks that the MP3 sound of each file decodes with the library's decoder.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(H264Fixture)]
    [Arguments(Mpeg2Fixture)]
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

    /// <summary>Checks that a seek lands on the last picture key frame at or before the target, using the file's simple index.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(H264Fixture)]
    [Arguments(MotionJpegFixture)]
    public async Task Seek_InsideTheFile_LandsOnAKeyFrameAtOrBefore(string name)
    {
        using var container = Required.Value(MediaContainers.Open(PathOf(name)));
        var packet = new MediaPacket();
        await Assert.That(container.Seek(TimeSpan.FromSeconds(SeekTarget))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsLessThanOrEqualTo(SeekTarget);
        await Assert.That(packet.Time).IsGreaterThan(SeekTarget - KeyFrameInterval);
        await Assert.That(packet.Track).IsEqualTo(0);
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(container.Seek(TimeSpan.Zero)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsLessThan(KeyFrameInterval);
    }

    /// <summary>Checks that the small packets fixture holds packets with several payloads and pictures spread over several packets.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SmallPackets_HasMultiplePayloadsAndFragmentedPictures()
    {
        var file = await File.ReadAllBytesAsync(PathOf(SmallPacketsFixture));
        var multiple = 0;
        for (var offset = file.AsSpan().IndexOf(AsfGuids.Data.ToByteArray(false)) + DataObjectPrefix; offset + SmallPacketSize <= file.Length; offset += SmallPacketSize)
        {
            multiple += AsfPacketHeader.Read(file.AsSpan(offset, SmallPacketSize), SmallPacketSize).HasMultiplePayloads ? 1 : 0;
        }

        var biggest = 0;
        using var container = Required.Value(MediaContainers.Open(PathOf(SmallPacketsFixture)));
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            biggest = Math.Max(biggest, packet.Length);
        }

        await Assert.That(multiple).IsGreaterThan(0);
        await Assert.That(biggest).IsGreaterThan(SmallPacketSize);
    }

    /// <summary>Checks that a track whose codec the library does not decode is skipped when looking for a track to play.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindTrack_UnknownPictureCodec_SkipsTheTrack()
    {
        var file = AsfTestFiles.Join(
            AsfTestFiles.Header(
                AsfTestFiles.FileProperties(AsfTestFiles.StandardPlayMilliseconds),
                AsfTestFiles.AudioStream(AsfTestFiles.AudioNumber, AsfTestFiles.PcmTag, 1, AsfTestFiles.SampleRate, AsfTestFiles.BytesPerSecond, []),
                AsfTestFiles.VideoStream(AsfTestFiles.VideoNumber, "WMV3", AsfTestFiles.PictureSize, AsfTestFiles.PictureSize, [])),
            AsfTestFiles.DataObject(AsfTestFiles.Whole(AsfTestFiles.AudioNumber, true, 1, 0, new byte[AsfTestFiles.PictureSize])));
        await using var stream = new MemoryStream(file);
        using var container = Required.Value(MediaContainers.Open(stream));

        await Assert.That(container.FindTrack(MediaTrackKind.Video)).IsEqualTo(-1);
        await Assert.That(container.FindTrack(MediaTrackKind.Audio)).IsEqualTo(0);
    }

    /// <summary>Checks that an MPEG-4 Part 2 picture stream is a track the library decodes, so it is found for playing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindTrack_Mpeg4PartTwoPictures_FindsTheTrack()
    {
        using var container = Required.Value(MediaContainers.Open(PathOf(Mpeg4Fixture)));

        await Assert.That(container.FindTrack(MediaTrackKind.Video)).IsEqualTo(0);
        await Assert.That(container.FindTrack(MediaTrackKind.Audio)).IsEqualTo(1);
    }

    /// <summary>Checks that a missing packet to fill is refused, and that reading at the end of the file gives false each time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_NullOrAtTheEnd_ThrowsOrReturnsFalse()
    {
        using var container = Required.Value(MediaContainers.Open(PathOf(MotionJpegFixture)));
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            await Assert.That(packet.Length).IsGreaterThan(0);
        }

        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(() => container.ReadPacket(TestArguments.Null<MediaPacket>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that a file cut short after it was opened gives false and an empty packet instead of throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_FileCutShortAfterOpening_ReturnsFalseAndClearsThePacket()
    {
        var stream = new MemoryStream(await File.ReadAllBytesAsync(PathOf(MotionJpegFixture)));
        using var container = Required.Value(MediaContainers.Open(stream));
        var packet = new MediaPacket();
        stream.SetLength(DataObjectPrefix);

        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(packet.Length).IsEqualTo(0);
    }

    /// <summary>Checks that a disposed container refuses to read or seek, and that disposing twice is harmless.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_Twice_ThenReadAndSeekThrow()
    {
        var container = Required.Value(MediaContainers.Open(PathOf(MotionJpegFixture)));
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
        await using var stream = new BigTiffEncoderTestsSequentialPixelStream(await File.ReadAllBytesAsync(PathOf(MotionJpegFixture)));

        await Assert.That(AsfContainer.TryOpen(stream)).IsNull();
    }

    /// <summary>Checks that a file that starts like ASF but is not is not opened, and the stream is left at its start.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_HeaderIdentifierWithNothingAfterIt_IsNullAndLeavesTheStreamAtItsStart()
    {
        await using var stream = new MemoryStream(AsfGuids.Header.ToByteArray(false));

        await Assert.That(AsfContainer.TryOpen(stream)).IsNull();
        await Assert.That(stream.Position).IsEqualTo(0);
    }

    /// <summary>Checks that files are found by their contents when opened through <see cref="MediaContainers"/>, by path and by stream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_AsfFile_IsFoundByItsContents()
    {
        using var byPath = MediaContainers.Open(PathOf(H264Fixture));
        await using var stream = File.OpenRead(PathOf(H264Fixture));
        using var byStream = MediaContainers.Open(stream);

        await Assert.That(byPath).IsNotNull();
        await Assert.That(byStream).IsNotNull();
        await Assert.That(Required.Value(byPath).Tracks.Count).IsEqualTo(Required.Value(byStream).Tracks.Count);
    }

    /// <summary>Gets the path of a fixture.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>The path.</returns>
    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.asf");
}
