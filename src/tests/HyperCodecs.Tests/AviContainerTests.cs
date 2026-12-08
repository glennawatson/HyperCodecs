// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.Avi;

namespace HyperCodecs.Tests;

/// <summary>Checks the AVI container against FFmpeg's reading of its files, and its codec naming, seeking and lifetime.</summary>
public sealed class AviContainerTests
{
    /// <summary>The folder next to the test assembly that holds the fixtures.</summary>
    private const string FixtureFolder = "Fixtures";

    /// <summary>The tracks in each FFmpeg fixture with sound.</summary>
    private const int TracksInFixtures = 2;

    /// <summary>A little less than the shortest FFmpeg fixture with sound plays, 0.4 seconds.</summary>
    private const double ShortestFixtureSeconds = 0.35;

    /// <summary>The largest difference between times that print the same to six decimal places.</summary>
    private const double TimeTolerance = 1e-6;

    /// <summary>The chunks in the seek test's video stream.</summary>
    private const int SeekPictures = 6;

    /// <summary>The picture whose key frame starts the second group in the seek test.</summary>
    private const int SecondKey = 3;

    /// <summary>The time the seek tests look for, inside the second group.</summary>
    private const double SeekTarget = 0.45;

    /// <summary>The samples a second of test sound.</summary>
    private const uint SoundRate = 8_000;

    /// <summary>The bytes of a 16-bit mono sample.</summary>
    private const ushort SoundBlock = 2;

    /// <summary>The bits of a 16-bit sample.</summary>
    private const ushort SoundBits = 16;

    /// <summary>The bytes of each test sound chunk.</summary>
    private const int SoundChunk = 800;

    /// <summary>The bytes of each test video chunk.</summary>
    private const int PictureChunk = 4;

    /// <summary>The AVIIF_KEYFRAME flag.</summary>
    private const uint KeyFlag = 0x10;

    /// <summary>The bytes a truncated test file keeps.</summary>
    private const int KeptBytes = 20;

    /// <summary>Checks every packet of a file FFmpeg wrote against the stream, time, duration, size, key flag and SHA-256 ffprobe reports.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [Test]
    [Arguments("avi-mjpeg-pcm")]
    [Arguments("avi-flv1-mp3")]
    [Arguments("avi-mpeg1-alaw")]
    [Arguments("avi-mpeg2")]
    [Arguments("avi-h263-mulaw")]
    [Arguments("avi-ffv1-aac")]
    [Arguments("avi-h264-pcm")]
    [Arguments("avi-vp8-float")]
    public async Task ReadPacket_FfmpegFile_MatchesFfprobePacketForPacket(string name)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, FixtureFolder);
        using var container = MediaContainers.Open(Path.Combine(folder, $"{name}.avi")) ?? throw new InvalidDataException($"{name} did not open.");
        await FfmpegPacketList.AssertMatchesAsync(container, Path.Combine(folder, $"{name}.packets"), TimeTolerance);
    }

    /// <summary>Checks that the codecs of FFmpeg's files are named, with the sound formats' fields.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <param name="video">The expected video codec.</param>
    /// <param name="sound">The expected sound codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [Test]
    [Arguments("avi-mjpeg-pcm", MediaCodec.MotionJpeg, MediaCodec.Pcm)]
    [Arguments("avi-flv1-mp3", MediaCodec.SorensonSpark, MediaCodec.Mp3)]
    [Arguments("avi-mpeg1-alaw", MediaCodec.Mpeg1Video, MediaCodec.ALaw)]
    [Arguments("avi-h263-mulaw", MediaCodec.H263, MediaCodec.MuLaw)]
    [Arguments("avi-ffv1-aac", MediaCodec.Ffv1, MediaCodec.Aac)]
    [Arguments("avi-vp8-float", MediaCodec.Vp8, MediaCodec.PcmFloat)]
    [Arguments("avi-h264-pcm", MediaCodec.H264, MediaCodec.Pcm)]
    public async Task Open_FfmpegFile_NamesTheCodecs(string name, MediaCodec video, MediaCodec sound)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.avi")) ?? throw new InvalidDataException($"{name} did not open.");
        await Assert.That(container.Tracks.Count).IsEqualTo(TracksInFixtures);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(video);
        await Assert.That(container.Tracks[0].Width).IsGreaterThan(0);
        await Assert.That(container.Tracks[1].Codec).IsEqualTo(sound);
        await Assert.That(container.Tracks[1].SampleRate).IsGreaterThan(0);
        await Assert.That(container.Tracks[1].Channels).IsEqualTo(1);
        await Assert.That(container.Duration.TotalSeconds).IsGreaterThan(ShortestFixtureSeconds);
    }

    /// <summary>Checks that every packet of each FFmpeg file decodes with the library's decoders, giving one picture for each video packet.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open, or has a packet for a missing sound track.</exception>
    /// <exception cref="NotSupportedException">No decoder handles the video track.</exception>
    [Test]
    [Arguments("avi-mjpeg-pcm")]
    [Arguments("avi-flv1-mp3")]
    [Arguments("avi-mpeg1-alaw")]
    [Arguments("avi-mpeg2")]
    [Arguments("avi-h263-mulaw")]
    [Arguments("avi-ffv1-aac")]
    [Arguments("avi-h264-pcm")]
    [Arguments("avi-vp8-float")]
    public async Task Decode_FfmpegFile_EveryPacketDecodes(string name)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.avi")) ?? throw new InvalidDataException($"{name} did not open.");
        var videoIndex = container.FindTrack(MediaTrackKind.Video);
        var soundIndex = container.FindTrack(MediaTrackKind.Audio);
        using var video = VideoDecoders.Create(container.Tracks[videoIndex]) ?? throw new NotSupportedException($"No video decoder for {name}.");
        using var sound = soundIndex < 0 ? null : AudioDecoders.Create(container.Tracks[soundIndex]);
        var frames = new List<VideoFrame>();
        var samples = new PcmBuffer();
        var pictures = 0;
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == videoIndex)
            {
                pictures++;
                video.Decode(packet, frames);
            }
            else
            {
                (sound ?? throw new InvalidDataException($"{name} has a packet for a missing sound track.")).Decode(packet, samples);
            }
        }

        video.Flush(frames);
        await Assert.That(frames.Count).IsEqualTo(pictures);
        await Assert.That(soundIndex < 0 || samples.Count > 0).IsTrue();
    }

    /// <summary>Checks that H.264 stored as a byte stream, with no configuration in its format, takes its parameter sets from its first packet and decodes to FFmpeg's pictures.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Pictures_ByteStreamH264_MatchTheReferenceSampleForSample() => VideoFixtures.AssertPicturesMatchAsync("avi-h264-pcm", ".avi");

    /// <summary>Checks that the AAC and FFV1 streams carry their configuration bytes, and the VP6 and Motion JPEG streams none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">A fixture did not open.</exception>
    [Test]
    public async Task Open_ConfigurationBytes_GoToTheCodecsThatTakeThem()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, FixtureFolder);
        using var ffv1 = MediaContainers.Open(Path.Combine(folder, "avi-ffv1-aac.avi")) ?? throw new InvalidDataException("avi-ffv1-aac did not open.");
        using var motionJpeg = MediaContainers.Open(Path.Combine(folder, "avi-mjpeg-pcm.avi")) ?? throw new InvalidDataException("avi-mjpeg-pcm did not open.");
        using var vp6 = MediaContainers.Open(Path.Combine(folder, $"{Vp6BuiltFixtures.InterlacedSquare}.avi")) ?? throw new InvalidDataException($"{Vp6BuiltFixtures.InterlacedSquare} did not open.");
        await Assert.That(ffv1.Tracks[0].Configuration.Length).IsGreaterThan(0);
        await Assert.That(ffv1.Tracks[1].Configuration.Length).IsGreaterThan(0);
        await Assert.That(motionJpeg.Tracks[0].Configuration.Length).IsEqualTo(0);
        await Assert.That(motionJpeg.Tracks[1].Configuration.Length).IsEqualTo(0);
        await Assert.That(vp6.Tracks[0].Codec).IsEqualTo(MediaCodec.Vp6);
        await Assert.That(vp6.Tracks[0].Configuration.Length).IsEqualTo(0);
    }

    /// <summary>Checks the video codes the reader knows, in either case, and that the stream header's handler stands in for an unknown compression code.</summary>
    /// <param name="compression">The format's compression code.</param>
    /// <param name="handler">The stream header's handler code.</param>
    /// <param name="codec">The expected codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("VP60", "VP60", MediaCodec.Vp6)]
    [Arguments("vp61", "vp61", MediaCodec.Vp6)]
    [Arguments("VP62", "VP62", MediaCodec.Vp6)]
    [Arguments("VP6F", "VP6F", MediaCodec.Vp6Flash)]
    [Arguments("FLV4", "FLV4", MediaCodec.Vp6Flash)]
    [Arguments("VP6A", "VP6A", MediaCodec.Vp6Alpha)]
    [Arguments("mjpg", "mjpg", MediaCodec.MotionJpeg)]
    [Arguments("AVRn", "AVRn", MediaCodec.MotionJpeg)]
    [Arguments("dmb1", "dmb1", MediaCodec.MotionJpeg)]
    [Arguments("H264", "H264", MediaCodec.H264)]
    [Arguments("x264", "x264", MediaCodec.H264)]
    [Arguments("avc1", "avc1", MediaCodec.H264)]
    [Arguments("DAVC", "DAVC", MediaCodec.H264)]
    [Arguments("H263", "H263", MediaCodec.H263)]
    [Arguments("U263", "U263", MediaCodec.H263)]
    [Arguments("s263", "s263", MediaCodec.H263)]
    [Arguments("FLV1", "FLV1", MediaCodec.SorensonSpark)]
    [Arguments("mpg1", "mpg1", MediaCodec.Mpeg1Video)]
    [Arguments("PIM1", "PIM1", MediaCodec.Mpeg1Video)]
    [Arguments("mpg2", "mpg2", MediaCodec.Mpeg2Video)]
    [Arguments("PIM2", "PIM2", MediaCodec.Mpeg2Video)]
    [Arguments("MPEG", "MPEG", MediaCodec.Mpeg2Video)]
    [Arguments("VP80", "VP80", MediaCodec.Vp8)]
    [Arguments("FFV1", "FFV1", MediaCodec.Ffv1)]
    [Arguments("\0\0\0\0", "MJPG", MediaCodec.MotionJpeg)]
    [Arguments("XVID", "XVID", MediaCodec.Mpeg4Visual)]
    [Arguments("[]{}", "@@@@", MediaCodec.Unknown)]
    public async Task Open_VideoCode_NamesTheCodec(string compression, string handler, MediaCodec codec)
    {
        var stream = AviTestChunks.List(
            "strl",
            AviTestChunks.StreamHeader("vids", handler, new(1, AviTestFiles.FramesPerSecond, 0, 0)),
            AviTestChunks.BitmapFormat(compression, AviTestFiles.Width, -AviTestFiles.Height, []));
        using var container = AviTestFiles.OpenValid(AviTestFiles.File([stream]));
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(codec);
        await Assert.That(container.Tracks[0].Kind).IsEqualTo(MediaTrackKind.Video);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(AviTestFiles.Width);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(AviTestFiles.Height);
    }

    /// <summary>Checks the sound format tags the reader knows, including an extensible format's subtype.</summary>
    /// <param name="tag">The format tag.</param>
    /// <param name="codec">The expected codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((ushort)0x0001, MediaCodec.Pcm)]
    [Arguments((ushort)0x0003, MediaCodec.PcmFloat)]
    [Arguments((ushort)0x0006, MediaCodec.ALaw)]
    [Arguments((ushort)0x0007, MediaCodec.MuLaw)]
    [Arguments((ushort)0x0055, MediaCodec.Mp3)]
    [Arguments((ushort)0x00FF, MediaCodec.Aac)]
    [Arguments((ushort)0x706D, MediaCodec.Aac)]
    [Arguments((ushort)0x0050, MediaCodec.Mp2)]
    [Arguments((ushort)0x0051, MediaCodec.Unknown)]
    public async Task Open_SoundTag_NamesTheCodec(ushort tag, MediaCodec codec)
    {
        using var container = AviTestFiles.OpenValid(AviTestFiles.File([AviTestFiles.SoundList(new(tag, 1, SoundRate, SoundBlock, SoundBits), SoundBlock)]));
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(codec);
        await Assert.That(container.Tracks[0].Kind).IsEqualTo(MediaTrackKind.Audio);
        await Assert.That(container.Tracks[0].SampleRate).IsEqualTo((int)SoundRate);
        await Assert.That(container.Tracks[0].BitsPerSample).IsEqualTo((int)SoundBits);
    }

    /// <summary>Checks that an extensible sound format is named by its subtype, and an AAC format keeps its extra bytes as the configuration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_ExtensibleAndAacFormats_ReadTheirExtraBytes()
    {
        const ushort Extensible = 0xFFFE;
        const ushort Aac = 0x00FF;
        const ushort FloatBits = 32;
        const int ExtensibleExtra = 22;
        const int SubtypeAt = 6;
        byte[] floatSubtype = [3, 0, 0, 0, 0, 0, 0x10, 0, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71];
        var extensibleExtra = new byte[ExtensibleExtra];
        floatSubtype.CopyTo(extensibleExtra, SubtypeAt);
        byte[] audioSpecificConfiguration = [0x15, 0x88];
        var extensibleFormat = AviTestChunks.WaveFormat(new(Extensible, 1, SoundRate, sizeof(float), FloatBits), extensibleExtra);
        var extensible = AviTestChunks.List("strl", AviTestChunks.StreamHeader("auds", "\0\0\0\0", new(1, SoundRate, 0, 0)), extensibleFormat);
        var aacFormat = AviTestChunks.WaveFormat(new(Aac, 1, SoundRate, 0, 0), audioSpecificConfiguration);
        var aac = AviTestChunks.List("strl", AviTestChunks.StreamHeader("auds", "\0\0\0\0", new(1, SoundRate, 0, 0)), aacFormat);
        using var container = AviTestFiles.OpenValid(AviTestFiles.File([extensible, aac]));
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.PcmFloat);
        await Assert.That(container.Tracks[0].Configuration.Length).IsEqualTo(0);
        await Assert.That(container.Tracks[1].Codec).IsEqualTo(MediaCodec.Aac);
        await Assert.That(container.Tracks[1].Configuration.ToArray()).IsEquivalentTo((byte[])[0, 0, 0, 0, .. audioSpecificConfiguration]);
    }

    /// <summary>Checks that a seek lands on the last video key frame at or before the target, and before the start lands on the first packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_IntoAGroup_LandsOnItsKeyFrame()
    {
        using var container = AviTestFiles.OpenValid(SeekFile());
        await Assert.That(container.Seek(TimeSpan.FromSeconds(SeekTarget))).IsTrue();
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Track).IsEqualTo(0);
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(packet.Data[0]).IsEqualTo((byte)SecondKey);

        await Assert.That(container.Seek(TimeSpan.FromSeconds(-1))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data[0]).IsEqualTo((byte)0);
    }

    /// <summary>Checks that a file with only sound seeks on its sound packets, which are all key frames.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_SoundOnly_LandsOnTheSoundPacketAtTheTarget()
    {
        var sound = new AviTestSound(1, 1, SoundRate, SoundBlock, SoundBits);
        byte[][] chunks = [.. Enumerable.Range(0, SeekPictures).Select(static index => AviTestFiles.Data("00wb", SoundChunk, (byte)index))];
        using var container = AviTestFiles.OpenValid(AviTestFiles.File([AviTestFiles.SoundList(sound, SoundBlock)], AviTestFiles.Movie(chunks)));
        _ = container.Seek(TimeSpan.FromSeconds(SeekTarget));
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();

        // Each chunk holds 400 samples, 0.05 seconds, so 0.45 seconds falls in the last chunk.
        await Assert.That(packet.Data[0]).IsEqualTo((byte)(SeekPictures - 1));
    }

    /// <summary>Checks that disposing twice is harmless and that a disposed container refuses to read or seek.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_Twice_ThenReadAndSeekThrow()
    {
        var container = AviTestFiles.OpenValid(SeekFile());
        container.Dispose();
        container.Dispose();
        await Assert.That(() => container.ReadPacket(new())).Throws<ObjectDisposedException>();
        await Assert.That(() => container.Seek(TimeSpan.Zero)).Throws<ObjectDisposedException>();
        await Assert.That(Vp6TestNullArgument.Invoke(typeof(MediaContainer), container, nameof(MediaContainer.ReadPacket), [typeof(MediaPacket)], [null])).IsTypeOf<ArgumentNullException>();
    }

    /// <summary>Checks that a packet whose bytes have gone from the stream since it was opened ends reading.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [Test]
    public async Task ReadPacket_StreamShortened_StopsWithoutAPacket()
    {
        var stream = new MemoryStream();
        stream.Write(SeekFile());
        stream.Position = 0;
        using var container = MediaContainers.Open(stream) ?? throw new InvalidDataException("The AVI file did not open.");
        stream.SetLength(KeptBytes);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(packet.Length).IsEqualTo(0);
    }

    /// <summary>Checks that a stream that cannot seek is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_StreamThatCannotSeek_IsNull()
    {
        await using var stream = new BigTiffEncoderTestsSequentialPixelStream(SeekFile());
        await Assert.That(AviContainer.TryOpen(stream)).IsNull();
    }

    /// <summary>Gets a file of video in two groups of three pictures, interleaved with sound, with an original index.</summary>
    /// <returns>The file.</returns>
    private static byte[] SeekFile()
    {
        var sound = new AviTestSound(1, 1, SoundRate, SoundBlock, SoundBits);
        var chunks = new List<byte[]>();
        var entries = new List<AviTestIndexEntry>();
        for (var picture = 0; picture < SeekPictures; picture++)
        {
            var flags = picture % SecondKey == 0 ? KeyFlag : 0;
            chunks.Add(AviTestFiles.Data("00dc", PictureChunk, (byte)picture));
            chunks.Add(AviTestFiles.Data("01wb", SoundChunk, (byte)picture));
            entries.Add(new("00dc", flags, PictureChunk));
            entries.Add(new("01wb", 0, SoundChunk));
        }

        return AviTestFiles.File(
            [AviTestFiles.VideoList("VP60"), AviTestFiles.SoundList(sound, SoundBlock)],
            AviTestFiles.Movie([.. chunks]),
            AviTestChunks.LegacyIndex([.. entries]));
    }
}
