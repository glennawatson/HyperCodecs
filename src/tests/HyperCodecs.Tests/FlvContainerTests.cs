// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks the Flash Video container against Adobe's Video File Format Specification version 10.1, Annex E.</summary>
public sealed class FlvContainerTests
{
    /// <summary>The folder next to the test assembly that holds the fixtures.</summary>
    private const string FixtureFolder = "Fixtures";

    /// <summary>FFmpeg's QCIF Sorenson Spark file with AAC sound.</summary>
    private const string QcifWithAac = "flv-sorenson-qcif-aac.flv";

    /// <summary>FFmpeg's odd-sized Sorenson Spark file with PCM sound.</summary>
    private const string OddSizeWithPcm = "flv-sorenson-odd-pcm.flv";

    /// <summary>FFmpeg's Sorenson Spark file with many coefficient escapes and no sound.</summary>
    private const string Escapes = "flv-sorenson-escapes.flv";

    /// <summary>An H.264 file with B-pictures remuxed from MP4 into FLV.</summary>
    private const string H264WithBPictures = "h264-b-cabac-default.flv";

    /// <summary>The message when a built file does not open.</summary>
    private const string NotOpened = "The file did not open.";

    /// <summary>The script method name of the metadata.</summary>
    private const string MetadataMethod = "onMetaData";

    /// <summary>The metadata property of the width.</summary>
    private const string WidthName = "width";

    /// <summary>The metadata property of the height.</summary>
    private const string HeightName = "height";

    /// <summary>The metadata property of the duration.</summary>
    private const string DurationName = "duration";

    /// <summary>The name of a nested property.</summary>
    private const string InnerName = "inner";

    /// <summary>The video tag byte of a Sorenson key frame.</summary>
    private const byte SorensonKey = 0x12;

    /// <summary>The video tag byte of a Sorenson inter frame.</summary>
    private const byte SorensonInter = 0x22;

    /// <summary>The video tag byte of a Screen Video key frame, a codec this library does not decode.</summary>
    private const byte ScreenVideoKey = 0x13;

    /// <summary>The video tag byte of a Screen Video inter frame.</summary>
    private const byte ScreenVideoInter = 0x23;

    /// <summary>The video tag byte of an H.264 key frame.</summary>
    private const byte AvcKey = 0x17;

    /// <summary>The audio tag byte of 16-bit stereo little-endian PCM at 44 kHz.</summary>
    private const byte StereoPcm = 0x3F;

    /// <summary>The audio tag byte of AAC.</summary>
    private const byte Aac = 0xAF;

    /// <summary>The script value type of a number.</summary>
    private const byte NumberType = 0x00;

    /// <summary>The script value type of a Boolean.</summary>
    private const byte BooleanType = 0x01;

    /// <summary>The script value type of a string.</summary>
    private const byte StringType = 0x02;

    /// <summary>The script value type of an object.</summary>
    private const byte ObjectType = 0x03;

    /// <summary>The script value type of a movie clip, which is reserved.</summary>
    private const byte MovieClipType = 0x04;

    /// <summary>The script value type of null.</summary>
    private const byte NullType = 0x05;

    /// <summary>The script value type of undefined.</summary>
    private const byte UndefinedType = 0x06;

    /// <summary>The script value type of a reference.</summary>
    private const byte ReferenceType = 0x07;

    /// <summary>The script value type of an associative array.</summary>
    private const byte EcmaArrayType = 0x08;

    /// <summary>The script value type of the object end marker.</summary>
    private const byte ObjectEndType = 0x09;

    /// <summary>The script value type of a strict array.</summary>
    private const byte StrictArrayType = 0x0A;

    /// <summary>The script value type of a date.</summary>
    private const byte DateType = 0x0B;

    /// <summary>The script value type of a long string.</summary>
    private const byte LongStringType = 0x0C;

    /// <summary>The byte that fills test payloads.</summary>
    private const byte PayloadFill = 0x5A;

    /// <summary>The width of the QCIF fixture.</summary>
    private const int QcifWidth = 176;

    /// <summary>The height of the QCIF fixture.</summary>
    private const int QcifHeight = 144;

    /// <summary>The pictures in the QCIF fixture.</summary>
    private const int QcifPictures = 15;

    /// <summary>The sample rate of the QCIF fixture's sound.</summary>
    private const int QcifSampleRate = 22_050;

    /// <summary>Fewer samples than the QCIF fixture's one second of sound decodes to.</summary>
    private const int QcifMinimumSamples = 20_000;

    /// <summary>The width of the odd-sized fixture.</summary>
    private const int OddWidth = 162;

    /// <summary>The height of the odd-sized fixture.</summary>
    private const int OddHeight = 98;

    /// <summary>The sample rate of the odd-sized fixture's sound.</summary>
    private const int OddSampleRate = 11_025;

    /// <summary>The samples of the odd-sized fixture's sound.</summary>
    private const int OddSamples = 8_820;

    /// <summary>The bits of a 16-bit sample.</summary>
    private const int SixteenBits = 16;

    /// <summary>The seconds between pictures of the fixtures.</summary>
    private const double FramePeriod = 1D / QcifPictures;

    /// <summary>How far a time may be from the expected value, for millisecond rounding.</summary>
    private const double TimeTolerance = 0.002;

    /// <summary>The side of the hand-built pictures.</summary>
    private const int PictureSide = 16;

    /// <summary>A later tag time in milliseconds.</summary>
    private const int LaterMilliseconds = 40;

    /// <summary>A half-second tag time in milliseconds.</summary>
    private const int HalfSecondMilliseconds = 500;

    /// <summary>A one-second tag time in milliseconds.</summary>
    private const int SecondMilliseconds = 1_000;

    /// <summary>A width in metadata.</summary>
    private const int MetadataWidth = 320;

    /// <summary>A height in metadata.</summary>
    private const int MetadataHeight = 240;

    /// <summary>A duration in metadata.</summary>
    private const double MetadataSeconds = 2.5;

    /// <summary>The objects nested beyond the reader's depth limit.</summary>
    private const int DeepNesting = 40;

    /// <summary>The expected payload of a packet built with <see cref="Payload(byte)"/>.</summary>
    private static readonly byte[] PayloadBody = [PayloadFill, PayloadFill, PayloadFill, PayloadFill];

    /// <summary>Gets script values to skip, with whether the following property is still read.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<FlvScriptValueCase>> SkippedValues()
    {
        yield return static () => new([NumberType, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00], true);
        yield return static () => new([BooleanType, 0x01], true);
        yield return static () => new([StringType, 0x00, 0x02, 0x61, 0x62], true);
        yield return static () => new([ObjectType, .. Property(InnerName, 1), 0x00, 0x00, ObjectEndType], true);
        yield return static () => new([NullType], true);
        yield return static () => new([UndefinedType], true);
        yield return static () => new([ReferenceType, 0x00, 0x01], true);
        yield return static () => new([EcmaArrayType, 0x00, 0x00, 0x00, 0x01, .. Property(InnerName, 1), 0x00, 0x00, ObjectEndType], true);
        yield return static () => new([StrictArrayType, 0x00, 0x00, 0x00, 0x02, NullType, BooleanType, 0x00], true);
        yield return static () => new([DateType, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00], true);
        yield return static () => new([LongStringType, 0x00, 0x00, 0x00, 0x01, 0x78], true);
        yield return static () => new([MovieClipType], false);
        yield return static () => new([ObjectType, 0x00, 0x00, 0x01], false);
        yield return static () => new([ObjectType, .. Name(InnerName), MovieClipType], false);
        yield return static () => new([StrictArrayType, 0x00, 0x00, 0x00, 0x02, NullType], false);
        yield return static () => new([StrictArrayType, 0x00, 0x00], false);
        yield return static () => new([LongStringType, 0x00, 0x00, 0x00, 0x09], false);
        yield return static () => new(Nested(DeepNesting), false);
    }

    /// <summary>Checks the tracks and duration of an FFmpeg file holding Sorenson Spark video and AAC sound.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SorensonWithAac_DescribesBothTracks()
    {
        const int Tracks = 2;
        const double LongestSeconds = 1.1;
        using var container = OpenFixture(QcifWithAac);
        await Assert.That(container.Tracks.Count).IsEqualTo(Tracks);
        var video = container.Tracks[0];
        await Assert.That(video.Codec).IsEqualTo(MediaCodec.SorensonSpark);
        await Assert.That(video.Width).IsEqualTo(QcifWidth);
        await Assert.That(video.Height).IsEqualTo(QcifHeight);
        var audio = container.Tracks[1];
        await Assert.That(audio.Codec).IsEqualTo(MediaCodec.Aac);
        await Assert.That(audio.SampleRate).IsEqualTo(QcifSampleRate);
        await Assert.That(audio.Channels).IsEqualTo(1);
        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(audio.Configuration.Span)).IsEqualTo(0);
        await Assert.That(container.Duration.TotalSeconds).IsBetween(1, LongestSeconds);
        await Assert.That(container.FindTrack(MediaTrackKind.Audio)).IsEqualTo(1);
    }

    /// <summary>Checks that the AAC sound of an FLV file decodes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_AacSound_Decodes()
    {
        using var container = OpenFixture(QcifWithAac);
        await Assert.That(DecodeAudio(container)).IsGreaterThan(QcifMinimumSamples);
    }

    /// <summary>Checks the PCM track of an FFmpeg file and that its packets decode to the expected sample count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SorensonWithPcm_DescribesAndDecodesSound()
    {
        using var container = OpenFixture(OddSizeWithPcm);
        var audio = container.Tracks[1];
        await Assert.That(audio.Codec).IsEqualTo(MediaCodec.Pcm);
        await Assert.That(audio.SampleRate).IsEqualTo(OddSampleRate);
        await Assert.That(audio.Channels).IsEqualTo(1);
        await Assert.That(audio.BitsPerSample).IsEqualTo(SixteenBits);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(OddWidth);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(OddHeight);
        await Assert.That(DecodeAudio(container)).IsEqualTo(OddSamples);
    }

    /// <summary>Checks packet times, durations and key flags of the video stream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_VideoPackets_HaveFrameTimes()
    {
        const int SecondKeyFrame = 8;
        using var container = OpenFixture(QcifWithAac);
        var packet = new MediaPacket();
        var times = new List<double>();
        var keys = new List<bool>();
        var durations = new List<double>();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != 0)
            {
                continue;
            }

            times.Add(packet.Time);
            keys.Add(packet.IsKey);
            durations.Add(packet.Duration);
        }

        await Assert.That(times.Count).IsEqualTo(QcifPictures);
        await Assert.That(durations.TrueForAll(static duration => Math.Abs(duration - FramePeriod) <= TimeTolerance)).IsTrue();
        await Assert.That(times[1] - times[0]).IsBetween(FramePeriod - TimeTolerance, FramePeriod + TimeTolerance);
        await Assert.That(keys[0]).IsTrue();
        await Assert.That(keys[SecondKeyFrame]).IsTrue();
        await Assert.That(keys[1]).IsFalse();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks that seeking lands on the last key frame at or before the position, and that seeking back to the start works.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_ToMiddle_StartsAtPrecedingKeyFrame()
    {
        const double Target = 0.9;

        // FFmpeg starts the video 46 ms in, after the AAC encoder's priming, so the second key frame is at 579 ms.
        const double KeyFrameSeconds = 0.579;
        using var container = OpenFixture(QcifWithAac);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(Target))).IsTrue();
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Track).IsEqualTo(0);
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(packet.Time).IsBetween(KeyFrameSeconds - TimeTolerance, KeyFrameSeconds + TimeTolerance);
        await Assert.That(container.Seek(TimeSpan.Zero)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0);
    }

    /// <summary>Checks that opening by path owns the file and that a non-FLV stream is left to other containers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_PathAndForeignFile_BehaveAsProbes()
    {
        using (var container = MediaContainers.Open(FixturePath(Escapes)))
        {
            await Assert.That(container).IsNotNull();
            await Assert.That(Required.Value(container).Tracks.Single().Codec).IsEqualTo(MediaCodec.SorensonSpark);
        }

        byte[] foreignHeader = [0x46, 0x4C, 0x58, 0x01, 0x00, 0x00, 0x00, 0x00, 0x09];
        using var foreign = MediaContainers.Open(new MemoryStream(foreignHeader, writable: false));
        await Assert.That(foreign).IsNull();
    }

    /// <summary>Checks the header faults that stop a file opening.</summary>
    /// <param name="version">The version byte.</param>
    /// <param name="dataOffset">The header length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0, 9U)]
    [Arguments((byte)1, 8U)]
    public async Task Open_BadHeader_IsNotRecognized(byte version, uint dataOffset)
    {
        var file = new FlvTestFile(version, dataOffset).Tag(FlvTestFile.VideoType, 0, SorensonFrame(SorensonKey));
        using var container = file.Open();
        await Assert.That(container).IsNull();
    }

    /// <summary>Checks that a file whose header is cut short, or that holds only script data, is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_NoAudioOrVideo_IsNotRecognized()
    {
        byte[] shortHeader = [0x46, 0x4C, 0x56, 0x01];
        using var cutOff = MediaContainers.Open(new MemoryStream(shortHeader, writable: false));
        await Assert.That(cutOff).IsNull();
        using var scriptOnly = new FlvTestFile().Tag(FlvTestFile.ScriptType, 0, Metadata(Property(DurationName, MetadataSeconds))).Open();
        await Assert.That(scriptOnly).IsNull();
    }

    /// <summary>Checks that a larger header length is honoured.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_LongerHeader_FindsFirstTag()
    {
        const uint LongerHeader = 13;
        using var container = OpenFile(new FlvTestFile(1, LongerHeader).Tag(FlvTestFile.VideoType, 0, SorensonFrame(SorensonKey)));
        await Assert.That(container.Tracks[0].Width).IsEqualTo(PictureSide);
    }

    /// <summary>Checks that tags the reader cannot use are skipped: filtered, command, reserved, empty, Enhanced RTMP and cut-off tags.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_UnusableTags_AreSkipped()
    {
        const int ReservedType = 15;
        const double LaterSeconds = LaterMilliseconds / 1_000D;
        byte[] command = [0x52, 0x00];
        byte[] reserved = [0x01, 0x02, 0x03];
        byte[] enhanced = [0x90, 0x01, 0x02, 0x03, 0x04];
        byte[] headerOnly = [SorensonKey];
        byte[] aacHeaderOnly = [Aac];
        byte[] cutOffTag = [FlvTestFile.VideoType, 0x00, 0x00, 0x30, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x02];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.VideoType, 0, SorensonFrame(SorensonKey), filtered: true)
            .Tag(FlvTestFile.VideoType, 0, command)
            .Tag(ReservedType, 0, reserved)
            .Tag(FlvTestFile.VideoType, 0, [])
            .Tag(FlvTestFile.VideoType, 0, enhanced)
            .Tag(FlvTestFile.VideoType, 0, headerOnly)
            .Tag(FlvTestFile.AudioType, 0, [])
            .Tag(FlvTestFile.AudioType, 0, aacHeaderOnly)
            .Tag(FlvTestFile.VideoType, LaterMilliseconds, SorensonFrame(SorensonKey))
            .Raw(cutOffTag);
        using var container = OpenFile(file);
        var packet = new MediaPacket();
        await Assert.That(container.Tracks.Count).IsEqualTo(1);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(LaterSeconds);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks codecs this library does not decode: they keep their kind with an unknown codec, and the metadata size fills in.</summary>
    /// <param name="videoTag">The video tag byte.</param>
    /// <param name="audioTag">The audio tag byte.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0x18, (byte)0x6E)]
    [Arguments((byte)0x18, (byte)0x1E)]
    [Arguments((byte)0x18, (byte)0xB6)]
    public async Task Open_UndecodedCodecs_AreUnknownTracks(byte videoTag, byte audioTag)
    {
        byte[] video = [videoTag, 0x00, 0x00, 0x00];
        byte[] audio = [audioTag, 0x00, 0x00];
        byte[] properties = [.. Property(WidthName, MetadataWidth), .. Property(HeightName, MetadataHeight), .. Property(DurationName, MetadataSeconds)];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, Metadata(properties))
            .Tag(FlvTestFile.VideoType, 0, video)
            .Tag(FlvTestFile.AudioType, 0, audio);
        using var container = OpenFile(file);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(MetadataWidth);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(MetadataHeight);
        await Assert.That(container.Tracks[1].Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(container.Duration).IsEqualTo(TimeSpan.FromSeconds(MetadataSeconds));
        await Assert.That(container.FindTrack(MediaTrackKind.Video)).IsEqualTo(-1);
    }

    /// <summary>Checks each sound format's codec, rate, channels and sample width.</summary>
    /// <param name="tag">The audio tag byte.</param>
    /// <param name="codec">The expected codec.</param>
    /// <param name="rate">The expected sample rate.</param>
    /// <param name="channels">The expected channels.</param>
    /// <param name="bits">The expected bits per sample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0x00, MediaCodec.Pcm, 5_512, 1, 8)]
    [Arguments((byte)0x37, MediaCodec.Pcm, 11_025, 2, 16)]
    [Arguments((byte)0x2B, MediaCodec.Mp3, 22_050, 2, 0)]
    [Arguments((byte)0xE2, MediaCodec.Mp3, 8_000, 1, 0)]
    [Arguments((byte)0x7E, MediaCodec.ALaw, 8_000, 1, 8)]
    [Arguments((byte)0x8F, MediaCodec.MuLaw, 8_000, 2, 8)]
    [Arguments(StereoPcm, MediaCodec.Pcm, 44_100, 2, 16)]
    public async Task Open_SoundFormat_DescribesTrack(byte tag, MediaCodec codec, int rate, int channels, int bits)
    {
        using var container = OpenFile(new FlvTestFile().Tag(FlvTestFile.AudioType, 0, Payload(tag)));
        var track = container.Tracks.Single();
        await Assert.That(track.Codec).IsEqualTo(codec);
        await Assert.That(track.SampleRate).IsEqualTo(rate);
        await Assert.That(track.Channels).IsEqualTo(channels);
        await Assert.That(track.BitsPerSample).IsEqualTo(bits);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.ToArray()).IsEquivalentTo(PayloadBody);
    }

    /// <summary>Checks an AAC configuration the decoder cannot read: the track keeps the tag's rate and channels.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_UnreadableAacConfiguration_KeepsTagValues()
    {
        const int TagRate = 44_100;
        const int TagChannels = 2;
        const int ConfigurationBytes = 2;
        byte[] configuration = [Aac, 0x00, 0x0C, 0x0C];
        byte[] frame = [Aac, 0x01, 0x09, 0x09];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.AudioType, 0, configuration)
            .Tag(FlvTestFile.AudioType, 0, frame);
        using var container = OpenFile(file);
        var track = container.Tracks.Single();
        await Assert.That(track.SampleRate).IsEqualTo(TagRate);
        await Assert.That(track.Channels).IsEqualTo(TagChannels);
        await Assert.That(track.Configuration.Length).IsEqualTo(sizeof(int) + ConfigurationBytes);
    }

    /// <summary>Checks an AAC track with no configuration tag: the decoder configuration holds only the priming count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_AacWithoutConfiguration_HasPrimingOnly()
    {
        byte[] frame = [Aac, 0x01, 0x09, 0x09];
        using var container = OpenFile(new FlvTestFile().Tag(FlvTestFile.AudioType, 0, frame));
        await Assert.That(container.Tracks.Single().Configuration.Length).IsEqualTo(sizeof(int));
        await Assert.That(AudioDecoders.Create(container.Tracks.Single())).IsNull();
    }

    /// <summary>Checks an H.264 track whose configuration is damaged: the size comes from the metadata, and only the first configuration is kept.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DamagedAvcConfiguration_UsesMetadataSize()
    {
        const int PictureBytes = 5;
        byte[] firstConfiguration = [AvcKey, 0x00, 0x00, 0x00, 0x00, 0x01, 0x02];
        byte[] secondConfiguration = [AvcKey, 0x00, 0x00, 0x00, 0x00, 0x09, 0x09];
        byte[] endOfSequence = [AvcKey, 0x02, 0x00, 0x00, 0x00];
        byte[] picture = [AvcKey, 0x01, 0xFF, 0xFF, 0xFE, 0x00, 0x00, 0x00, 0x01, 0x05];
        byte[] emptyPicture = [AvcKey, 0x01, 0x00];
        byte[] expectedConfiguration = [0x01, 0x02];
        byte[] properties = [.. Property(WidthName, MetadataWidth), .. Property(HeightName, MetadataHeight)];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, Metadata(properties))
            .Tag(FlvTestFile.VideoType, 0, firstConfiguration)
            .Tag(FlvTestFile.VideoType, 0, secondConfiguration)
            .Tag(FlvTestFile.VideoType, 0, endOfSequence)
            .Tag(FlvTestFile.VideoType, 0, picture)
            .Tag(FlvTestFile.VideoType, 0, emptyPicture);
        using var container = OpenFile(file);
        var track = container.Tracks.Single();
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.H264);
        await Assert.That(track.Width).IsEqualTo(MetadataWidth);
        await Assert.That(track.Configuration.ToArray()).IsEquivalentTo(expectedConfiguration);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0);
        await Assert.That(packet.Length).IsEqualTo(PictureBytes);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks an H.264 track whose configuration record is cut short, which the decoder does not read: the file still opens and the size comes from the metadata.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_UnsupportedAvcConfiguration_UsesMetadataSize()
    {
        // The start of FFmpeg's libx264 High 4:2:2 configuration record, which stops inside the sequence parameter set.
        const string CutShortConfiguration = "017A000AFFE10018677A000ABCD9496C04";
        byte[] tag = [AvcKey, 0x00, 0x00, 0x00, 0x00, .. Convert.FromHexString(CutShortConfiguration)];
        byte[] properties = [.. Property(WidthName, MetadataWidth), .. Property(HeightName, MetadataHeight)];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, Metadata(properties))
            .Tag(FlvTestFile.VideoType, 0, tag);
        using var container = OpenFile(file);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.H264);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(MetadataWidth);
        await Assert.That(VideoDecoders.Create(container.Tracks[0])).IsNull();
    }

    /// <summary>Checks a Sorenson track whose first picture uses a version Flash Player does not define: the size comes from the metadata.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_UnsupportedSorensonVersion_UsesMetadataSize()
    {
        const int UndefinedVersion = 2;
        const int Quantizer = 4;
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new Bits.MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, new(UndefinedVersion, SorensonSparkPackets.ByteSizeCode, PictureSide, PictureSide, SorensonSparkPackets.IntraType, Quantizer, 0));
        byte[] tag = [SorensonKey, .. buffer.AsSpan(0, writer.Complete())];
        byte[] properties = [.. Property(WidthName, MetadataWidth), .. Property(HeightName, MetadataHeight)];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, Metadata(properties))
            .Tag(FlvTestFile.VideoType, 0, tag);
        using var container = OpenFile(file);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(MetadataWidth);
    }

    /// <summary>Checks that only the first metadata tag counts, that an oversized script tag is not read, and that a VP6 tag too short for its header is skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_LaterAndOversizedScriptTags_AreIgnored()
    {
        const int OversizedBytes = (1 << 20) + 1;
        const int OtherWidth = 99;
        byte[] vp6HeaderOnly = [0x14];
        byte[] vp6 = [0x14, 0x00, 0x00];
        var oversized = new byte[OversizedBytes];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, oversized)
            .Tag(FlvTestFile.ScriptType, 0, Metadata(Property(WidthName, MetadataWidth)))
            .Tag(FlvTestFile.ScriptType, 0, Metadata(Property(WidthName, OtherWidth)))
            .Tag(FlvTestFile.VideoType, 0, vp6HeaderOnly)
            .Tag(FlvTestFile.VideoType, 0, vp6);
        using var container = OpenFile(file);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Vp6Flash);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(MetadataWidth);
    }

    /// <summary>Checks a Sorenson track whose first picture header is damaged: the size comes from the metadata instead.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DamagedSorensonHeader_UsesMetadataSize()
    {
        byte[] damaged = [SorensonKey, 0xFF, 0xFF, 0xFF];
        byte[] properties = [.. Property(WidthName, MetadataWidth), .. Property(HeightName, MetadataHeight)];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, Metadata(properties))
            .Tag(FlvTestFile.VideoType, 0, damaged);
        using var container = OpenFile(file);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(MetadataWidth);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(MetadataHeight);
    }

    /// <summary>Checks the metadata values that are ignored: fractions, negative and non-finite numbers, other script names, and other properties.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_UnusableMetadataValues_AreIgnored()
    {
        const double Fraction = 10.5;
        const double Negative = -4;
        const double FrameRate = 25;
        const double LastTagSeconds = 2;
        var cuePoint = Script("onCuePoint", ObjectType, Property(WidthName, MetadataWidth));
        byte[] properties = [.. Property(WidthName, Fraction), .. Property(HeightName, Negative), .. Property(DurationName, double.NaN), .. Property("framerate", FrameRate)];
        byte[] key = [ScreenVideoKey, 0x00];
        byte[] inter = [ScreenVideoInter, 0x00];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, cuePoint)
            .Tag(FlvTestFile.ScriptType, 0, Script(MetadataMethod, ObjectType, properties))
            .Tag(FlvTestFile.VideoType, 0, key)
            .Tag(FlvTestFile.VideoType, SecondMilliseconds, inter);
        using var container = OpenFile(file);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(0);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(0);
        await Assert.That(container.Duration).IsEqualTo(TimeSpan.FromSeconds(LastTagSeconds));
    }

    /// <summary>Checks that every script value type is skipped to reach a later property, and that damaged values stop the read without failing.</summary>
    /// <param name="value">The value and whether the width after it is read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(SkippedValues))]
    public async Task Open_SkippedMetadataValue_ReachesLaterProperty(FlvScriptValueCase value)
    {
        ArgumentNullException.ThrowIfNull(value);
        byte[] properties = [.. Name("skipped"), .. value.Value, .. Property(WidthName, MetadataWidth)];
        byte[] key = [ScreenVideoKey, 0x00];
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, Script(MetadataMethod, EcmaArrayType, properties))
            .Tag(FlvTestFile.VideoType, 0, key);
        using var container = OpenFile(file);
        await Assert.That(container.Tracks[0].Width).IsEqualTo(value.ReachesWidth ? MetadataWidth : 0);
    }

    /// <summary>Checks the script tags that are not read as metadata: a name of another type, a non-object value, cut-off counts and names.</summary>
    /// <param name="data">The script tag data.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x02, 0x00, 0x0A, 0x6F, 0x6E, 0x4D, 0x65, 0x74, 0x61, 0x44, 0x61, 0x74, 0x61, 0x00 })]
    [Arguments(new byte[] { 0x02, 0x00, 0x0A, 0x6F, 0x6E, 0x4D, 0x65, 0x74, 0x61, 0x44, 0x61, 0x74, 0x61, 0x08, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x02, 0x00, 0x0A, 0x6F, 0x6E, 0x4D, 0x65, 0x74, 0x61, 0x44, 0x61, 0x74, 0x61 })]
    [Arguments(new byte[] { 0x02, 0x00, 0x28, 0x6F })]
    [Arguments(new byte[] { 0x02, 0x00 })]
    [Arguments(new byte[] { })]
    public async Task Open_ScriptWithoutMetadata_IsIgnored(byte[] data)
    {
        byte[] key = [ScreenVideoKey, 0x00];
        using var container = OpenFile(new FlvTestFile().Tag(FlvTestFile.ScriptType, 0, data).Tag(FlvTestFile.VideoType, 0, key));
        await Assert.That(container.Tracks[0].Width).IsEqualTo(0);
    }

    /// <summary>Checks that a file with no video key frame seeks on its sound packets, and that a negative time plays at zero.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_NoVideoKeyFrame_UsesSoundPackets()
    {
        const int NegativeTime = -0x0100_0000;
        const double Target = 0.7;
        const double HalfSecond = 0.5;
        var file = new FlvTestFile()
            .Tag(FlvTestFile.AudioType, NegativeTime, Payload(StereoPcm))
            .Tag(FlvTestFile.VideoType, 0, SorensonFrame(SorensonInter))
            .Tag(FlvTestFile.AudioType, HalfSecondMilliseconds, Payload(StereoPcm))
            .Tag(FlvTestFile.AudioType, SecondMilliseconds, Payload(StereoPcm));
        using var container = OpenFile(file);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(Target))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(HalfSecond);
        await Assert.That(packet.Duration).IsEqualTo(HalfSecond);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Duration).IsEqualTo(HalfSecond);
    }

    /// <summary>Checks a file with more packets than the first pooled index array holds, and seeking among them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_ManyPackets_IndexesAndSeeksEveryOne()
    {
        const int Packets = 2_500;
        const int MillisecondsApart = 20;
        const int TargetPacket = 2_000;
        const double TargetSeconds = TargetPacket * MillisecondsApart / 1_000D;
        var file = new FlvTestFile();
        for (var index = 0; index < Packets; index++)
        {
            _ = file.Tag(FlvTestFile.AudioType, index * MillisecondsApart, Payload(StereoPcm));
        }

        using var container = OpenFile(file);
        var packet = new MediaPacket();
        var count = 0;
        while (container.ReadPacket(packet))
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(Packets);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(TargetSeconds))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(TargetSeconds);
    }

    /// <summary>Checks that a disposed container can be disposed again and refuses reads and seeks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_Twice_IsSafeAndLaterUseThrows()
    {
        var container = OpenFile(new FlvTestFile().Tag(FlvTestFile.AudioType, 0, Payload(StereoPcm)));
        container.Dispose();
        container.Dispose();
        await Assert.That(() => container.ReadPacket(new())).Throws<ObjectDisposedException>();
        await Assert.That(() => container.Seek(TimeSpan.Zero)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks that a metadata duration longer than any tag time can reach is ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DurationBeyondTagTimes_IsIgnored()
    {
        const double Huge = 1e300;

        // The last packet starts at one second and lasts as long as the gap before it.
        const double LastPacketEnds = 1.5;
        var file = new FlvTestFile()
            .Tag(FlvTestFile.ScriptType, 0, Metadata(Property(DurationName, Huge)))
            .Tag(FlvTestFile.AudioType, HalfSecondMilliseconds, Payload(StereoPcm))
            .Tag(FlvTestFile.AudioType, SecondMilliseconds, Payload(StereoPcm));
        using var container = OpenFile(file);
        await Assert.That(container.Duration).IsEqualTo(TimeSpan.FromSeconds(LastPacketEnds));
    }

    /// <summary>Checks that a read past the end of a stream that shrank after opening fails cleanly.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_StreamShrunkAfterOpen_ReturnsFalse()
    {
        const int RemovedBytes = 8;
        var bytes = new FlvTestFile().Tag(FlvTestFile.AudioType, 0, Payload(StereoPcm)).ToArray();
        var stream = new MemoryStream();
        stream.Write(bytes);
        stream.Position = 0;
        using var container = MediaContainers.Open(stream);
        await Assert.That(container).IsNotNull();
        stream.SetLength(bytes.Length - RemovedBytes);
        var packet = new MediaPacket();
        await Assert.That(Required.Value(container).ReadPacket(packet)).IsFalse();
        await Assert.That(packet.Length).IsEqualTo(0);
        await Assert.That(() => container.ReadPacket(TestArguments.Null<MediaPacket>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that damaged copies of the fixtures open or are rejected, and decode or fail, only in the documented ways.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DamagedFiles_FailOnlyWithDataErrors()
    {
        const int MostChanges = 8;
        const int Iterations = 300;
        var originals = new[] { QcifWithAac, OddSizeWithPcm, H264WithBPictures }
            .Select(static name => File.ReadAllBytes(FixturePath(name)))
            .ToArray();
        var damage = Gen.Select(
            Gen.Int[0, originals.Length - 1],
            Gen.Int[0, int.MaxValue].Array[1, MostChanges],
            Gen.Byte.Array[MostChanges]);
        await Assert.That(() => damage.Sample(
            sample =>
            {
                var bytes = (byte[])originals[sample.Item1].Clone();
                for (var index = 0; index < sample.Item2.Length; index++)
                {
                    bytes[sample.Item2[index] % bytes.Length] = sample.Item3[index];
                }

                DecodeAll(bytes);
            },
            iter: Iterations)).ThrowsNothing();
    }

    /// <summary>Gets the path of a fixture.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The path.</returns>
    private static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, FixtureFolder, name);

    /// <summary>Opens a fixture.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The container.</returns>
    /// <exception cref="InvalidOperationException">The fixture did not open.</exception>
    private static MediaContainer OpenFixture(string name) => MediaContainers.Open(FixturePath(name)) ?? throw new InvalidOperationException(NotOpened);

    /// <summary>Opens a built file.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The container.</returns>
    /// <exception cref="InvalidOperationException">The file did not open.</exception>
    private static MediaContainer OpenFile(FlvTestFile file) => file.Open() ?? throw new InvalidOperationException(NotOpened);

    /// <summary>Decodes every sound packet of a container.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The samples per channel decoded.</returns>
    /// <exception cref="NotSupportedException">The sound track has no decoder.</exception>
    private static int DecodeAudio(MediaContainer container)
    {
        var index = container.FindTrack(MediaTrackKind.Audio);
        var track = container.Tracks[index];
        using var decoder = AudioDecoders.Create(track) ?? throw new NotSupportedException("No sound decoder.");
        var output = new PcmBuffer();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != index)
            {
                continue;
            }

            decoder.Decode(packet, output);
        }

        return output.Count / track.Channels;
    }

    /// <summary>Opens and decodes every packet of a file, letting only data and unsupported-feature errors through to be caught.</summary>
    /// <param name="bytes">The file.</param>
    private static void DecodeAll(byte[] bytes)
    {
        using var container = MediaContainers.Open(new MemoryStream(bytes, writable: false));
        if (container is null)
        {
            return;
        }

        var decoders = container.Tracks.Select(static track => (IDisposable?)VideoDecoders.Create(track) ?? AudioDecoders.Create(track)).ToArray();
        try
        {
            var packet = new MediaPacket();
            var frames = new List<VideoFrame>();
            var sound = new PcmBuffer();
            while (container.ReadPacket(packet))
            {
                DecodePacket(decoders[packet.Track], packet, frames, sound);
            }
        }
        finally
        {
            foreach (var decoder in decoders)
            {
                decoder?.Dispose();
            }
        }
    }

    /// <summary>Decodes one packet, ignoring the errors a damaged packet may raise.</summary>
    /// <param name="decoder">The track's decoder, or null when there is none.</param>
    /// <param name="packet">The packet.</param>
    /// <param name="frames">Receives pictures.</param>
    /// <param name="sound">Receives samples.</param>
    private static void DecodePacket(IDisposable? decoder, MediaPacket packet, List<VideoFrame> frames, PcmBuffer sound)
    {
        try
        {
            switch (decoder)
            {
                case VideoDecoder video:
                {
                    video.Decode(packet, frames);
                    frames.Clear();
                    break;
                }

                case AudioDecoder audio:
                {
                    audio.Decode(packet, sound);
                    sound.Clear();
                    break;
                }
            }
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            // A damaged packet may be rejected; decoding carries on with the next one.
        }
    }

    /// <summary>Writes a one-macroblock Sorenson Spark intra picture behind a video tag byte.</summary>
    /// <param name="tag">The video tag byte.</param>
    /// <returns>The tag data.</returns>
    private static byte[] SorensonFrame(byte tag)
    {
        const int Quantizer = 4;
        const byte Luma = 0x40;
        var buffer = new byte[SorensonSparkPackets.PacketBytes];
        var writer = new Bits.MostSignificantBitWriter(buffer);
        SorensonSparkPackets.WriteHeader(ref writer, new(1, SorensonSparkPackets.ByteSizeCode, PictureSide, PictureSide, SorensonSparkPackets.IntraType, Quantizer, 0));
        SorensonSparkPackets.WriteConstantIntra(ref writer, Luma, SorensonSparkPackets.MiddleConstant);
        return [tag, .. buffer.AsSpan(0, writer.Complete())];
    }

    /// <summary>Writes a tag byte followed by the test payload.</summary>
    /// <param name="tag">The tag byte.</param>
    /// <returns>The tag data.</returns>
    private static byte[] Payload(byte tag) => [tag, .. PayloadBody];

    /// <summary>Writes an onMetaData script body holding properties.</summary>
    /// <param name="properties">The encoded properties.</param>
    /// <returns>The script tag data.</returns>
    private static byte[] Metadata(byte[] properties) => Script(MetadataMethod, EcmaArrayType, properties);

    /// <summary>Writes a script body: the method name, then an object or associative array of properties and its end marker.</summary>
    /// <param name="name">The method name.</param>
    /// <param name="type">The value type: object or associative array.</param>
    /// <param name="properties">The encoded properties.</param>
    /// <returns>The script tag data.</returns>
    private static byte[] Script(string name, byte type, byte[] properties)
    {
        byte[] count = type == EcmaArrayType ? [0x00, 0x00, 0x00, 0x01] : [];
        return [StringType, .. Name(name), type, .. count, .. properties, 0x00, 0x00, ObjectEndType];
    }

    /// <summary>Writes a property whose value is a number.</summary>
    /// <param name="name">The property name.</param>
    /// <param name="value">The number.</param>
    /// <returns>The encoded property.</returns>
    private static byte[] Property(string name, double value)
    {
        var number = new byte[sizeof(double)];
        BinaryPrimitives.WriteDoubleBigEndian(number, value);
        return [.. Name(name), NumberType, .. number];
    }

    /// <summary>Writes a string with a 16-bit length.</summary>
    /// <param name="name">The string.</param>
    /// <returns>The encoded string.</returns>
    private static byte[] Name(string name) => [0x00, (byte)name.Length, .. System.Text.Encoding.ASCII.GetBytes(name)];

    /// <summary>Writes objects nested deeper than the reader follows.</summary>
    /// <param name="depth">How many objects.</param>
    /// <returns>The encoded value.</returns>
    private static byte[] Nested(int depth)
    {
        var bytes = new List<byte>();
        for (var level = 0; level < depth; level++)
        {
            bytes.Add(ObjectType);
            bytes.AddRange(Name(InnerName));
        }

        bytes.Add(NumberType);
        bytes.AddRange(new byte[sizeof(double)]);
        return [.. bytes];
    }
}
