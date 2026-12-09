// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests how the first sample entry of a track's sample description becomes a media track.</summary>
public sealed class Mp4SampleEntriesTests
{
    /// <summary>The sample rate written in the audio entries.</summary>
    private const int Rate = 44_100;

    /// <summary>The sample rate of an Opus track, which is always 48 kHz.</summary>
    private const int OpusRate = 48_000;

    /// <summary>The width of the visual entries.</summary>
    private const int Width = 64;

    /// <summary>The height of the visual entries.</summary>
    private const int Height = 48;

    /// <summary>The object type indication of MPEG-4 audio.</summary>
    private const int AacObject = 0x40;

    /// <summary>The object type indication of MPEG-4 visual.</summary>
    private const int VisualObject = 0x20;

    /// <summary>The bytes of an Opus identification header without a channel mapping.</summary>
    private const int OpusHeadLength = 19;

    /// <summary>The bytes of a FLAC stream information block.</summary>
    private const int FlacInformationLength = 34;

    /// <summary>The flag of an elementary stream descriptor that says a stream dependence follows.</summary>
    private const int DependenceFlag = 0x80;

    /// <summary>The flag of an elementary stream descriptor that says a URL follows.</summary>
    private const int UrlFlag = 0x40;

    /// <summary>The flag of an elementary stream descriptor that says an OCR stream follows.</summary>
    private const int OcrFlag = 0x20;

    /// <summary>The number of samples in the text track.</summary>
    private const int TextSamples = 2;

    /// <summary>The size of a text sample.</summary>
    private const int TextSampleSize = 6;

    /// <summary>The length of the text in a text sample whose length field is larger than the sample.</summary>
    private const int TextLength = 4;

    /// <summary>The length of a box that is shorter than any entry or specific box needs.</summary>
    private const int ShortLength = 10;

    /// <summary>The bytes of padding in entries whose content does not matter.</summary>
    private const int Padding = 32;

    /// <summary>The sound description version that this reader does not read.</summary>
    private const int VersionTwo = 2;

    /// <summary>The channel count of the audio entries.</summary>
    private const int Stereo = 2;

    /// <summary>The pre-skip written in the Opus specific box.</summary>
    private const int PreSkip = 312;

    /// <summary>The track id of the companion track.</summary>
    private const int CompanionIdentifier = 2;

    /// <summary>Some bytes whose content matters only when they come back unchanged.</summary>
    private static readonly byte[] Triplet = [0x01, 0x02, 0x03];

    /// <summary>A field atom of two fields with the bottom field first.</summary>
    private static readonly byte[] FieldPair = [0x02, 0x06];

    /// <summary>A field atom with a field count that does not exist.</summary>
    private static readonly byte[] InvalidFieldAtom = [0x03, 0x00, 0x00];

    /// <summary>The bytes of the AAC decoder specific information.</summary>
    private static readonly byte[] AacSpecific = [0x12, 0x10];

    /// <summary>Checks that an elementary stream object type picks the codec.</summary>
    /// <param name="objectType">The object type indication.</param>
    /// <param name="expected">The codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x40, MediaCodec.Aac)]
    [Arguments(0x66, MediaCodec.Aac)]
    [Arguments(0x67, MediaCodec.Aac)]
    [Arguments(0x68, MediaCodec.Aac)]
    [Arguments(0x69, MediaCodec.Mp3)]
    [Arguments(0x6B, MediaCodec.Mp3)]
    [Arguments(0x6A, MediaCodec.Unknown)]
    [Arguments(0x21, MediaCodec.Unknown)]
    public async Task Describe_ElementaryStreamObjectType_PicksTheCodec(int objectType, MediaCodec expected)
    {
        var track = Describe("soun", Mp4TestSampleEntries.Audio("mp4a", Stereo, Rate, 0, Mp4TestSampleEntries.ElementaryStream(objectType, AacSpecific)));
        await Assert.That(track.Codec).IsEqualTo(expected);
        await Assert.That(track.SampleRate).IsEqualTo(Rate);
        await Assert.That(track.Channels).IsEqualTo(Stereo);
    }

    /// <summary>Checks that AAC without its specific information, and an entry without an elementary stream box, are not recognised.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_AacWithoutConfiguration_IsUnknown()
    {
        var noSpecific = Describe("soun", Mp4TestSampleEntries.Audio("mp4a", Stereo, Rate, 0, Mp4TestSampleEntries.ElementaryStream(AacObject, null)));
        var noBox = Describe("soun", Mp4TestSampleEntries.Audio("mp4a", Stereo, Rate, 0));
        await Assert.That(noSpecific.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(noBox.Codec).IsEqualTo(MediaCodec.Unknown);
    }

    /// <summary>Checks that the optional fields of an elementary stream descriptor are stepped over.</summary>
    /// <param name="flags">The flags of the descriptor.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(DependenceFlag)]
    [Arguments(UrlFlag)]
    [Arguments(OcrFlag)]
    [Arguments(DependenceFlag | UrlFlag | OcrFlag)]
    public async Task Describe_ElementaryStreamOptionalFields_AreSkipped(int flags)
    {
        byte[] url = [0x03, 0x61, 0x62, 0x63];
        byte[] flagBytes = [.. (flags & DependenceFlag) != 0 ? new byte[] { 0, 1 } : [], .. (flags & UrlFlag) != 0 ? url : [], .. (flags & OcrFlag) != 0 ? new byte[] { 0x00, 0x02 } : []];
        var track = Describe("soun", Mp4TestSampleEntries.Audio("mp4a", Stereo, Rate, 0, Mp4TestSampleEntries.ElementaryStream(AacObject, AacSpecific, flags, flagBytes)));
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Aac);
        await Assert.That(track.Configuration.Length).IsEqualTo(sizeof(int) + AacSpecific.Length);
    }

    /// <summary>Checks that damaged elementary stream descriptors give an unknown codec.</summary>
    /// <param name="descriptor">The bytes of the box after its version and flags.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[0])]
    [Arguments(new byte[] { 0x03 })]
    [Arguments(new byte[] { 0x03, 0x80, 0x80, 0x80, 0x80, 0x00 })]
    [Arguments(new byte[] { 0x03, 0x80 })]
    [Arguments(new byte[] { 0x03, 0x01, 0x00 })]
    [Arguments(new byte[] { 0x03, 0x03, 0x00, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x03, 0x03, 0x00, 0x00, 0x40 })]
    [Arguments(new byte[] { 0x03, 0x07, 0x00, 0x00, 0x00, 0x04, 0x02, 0x40, 0x00 })]
    public async Task Describe_DamagedElementaryStream_IsUnknown(byte[] descriptor)
    {
        var box = Mp4TestBoxes.FullBox("esds", 0, 0, descriptor);
        var track = Describe("soun", Mp4TestSampleEntries.Audio("mp4a", Stereo, Rate, 0, box));
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Unknown);
    }

    /// <summary>Checks the sound description versions and an entry that is too short.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_SoundDescriptionVersions_ReadOnlyVersionsZeroAndOne()
    {
        var esds = Mp4TestSampleEntries.ElementaryStream(AacObject, AacSpecific);
        var versionOne = Describe("soun", Mp4TestSampleEntries.Audio("mp4a", Stereo, Rate, 1, esds));
        var versionTwo = Describe("soun", Mp4TestSampleEntries.Audio("mp4a", Stereo, Rate, VersionTwo, esds));
        var tooShort = Describe("soun", Mp4TestBoxes.Box("mp4a", Mp4TestBoxes.Zeros(ShortLength)));
        await Assert.That(versionOne.Codec).IsEqualTo(MediaCodec.Aac);
        await Assert.That(versionTwo.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(versionTwo.SampleRate).IsEqualTo(Rate);
        await Assert.That(tooShort.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(tooShort.SampleRate).IsEqualTo(0);
    }

    /// <summary>Checks that an Opus specific box becomes an identification header, with and without a channel mapping.</summary>
    /// <param name="family">The channel mapping family.</param>
    /// <param name="expectedLength">The length of the identification header.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, OpusHeadLength)]
    [Arguments(1, OpusHeadLength + 4)]
    public async Task Describe_OpusSpecificBox_BuildsTheIdentificationHeader(int family, int expectedLength)
    {
        byte[] mapping = family == 0 ? [] : [0x02, 0x01, 0x00, 0x01];
        var box = Mp4TestBoxes.Box("dOps", [0x00, 0x02], Mp4TestBoxes.Short(PreSkip), Mp4TestBoxes.Number(OpusRate), Mp4TestBoxes.Short(0), [(byte)family], mapping);
        var track = Describe("soun", Mp4TestSampleEntries.Audio("Opus", Stereo, OpusRate, 0, box));
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Opus);
        await Assert.That(track.Configuration.Length).IsEqualTo(expectedLength);
        await Assert.That(track.Configuration.Span.StartsWith("OpusHead"u8)).IsTrue();
    }

    /// <summary>Checks that an Opus entry without a usable specific box is not recognised.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_OpusWithoutSpecificBox_IsUnknown()
    {
        var missing = Describe("soun", Mp4TestSampleEntries.Audio("Opus", Stereo, OpusRate, 0));
        var tooShort = Describe("soun", Mp4TestSampleEntries.Audio("Opus", Stereo, OpusRate, 0, Mp4TestBoxes.Box("dOps", Mp4TestBoxes.Zeros(ShortLength))));
        await Assert.That(missing.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(tooShort.Codec).IsEqualTo(MediaCodec.Unknown);
    }

    /// <summary>Checks that a FLAC specific box gives the stream information, and that a missing or short one is not recognised.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_FlacSpecificBox_GivesTheStreamInformation()
    {
        var good = Mp4TestBoxes.FullBox("dfLa", 0, 0, Mp4TestBoxes.Number(0), Mp4TestBoxes.Zeros(FlacInformationLength));
        var short34 = Mp4TestBoxes.FullBox("dfLa", 0, 0, Mp4TestBoxes.Number(0), Mp4TestBoxes.Zeros(FlacInformationLength - 1));
        var flac = Describe("soun", Mp4TestSampleEntries.Audio("fLaC", Stereo, Rate, 0, good));
        var missing = Describe("soun", Mp4TestSampleEntries.Audio("fLaC", Stereo, Rate, 0));
        var tooShort = Describe("soun", Mp4TestSampleEntries.Audio("fLaC", Stereo, Rate, 0, short34));
        await Assert.That(flac.Codec).IsEqualTo(MediaCodec.Flac);
        await Assert.That(flac.Configuration.Length).IsEqualTo(FlacInformationLength);
        await Assert.That(missing.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(tooShort.Codec).IsEqualTo(MediaCodec.Unknown);
    }

    /// <summary>Checks that an audio entry of a type this reader does not play is not recognised.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_UnknownAudioType_IsUnknown()
    {
        var track = Describe("soun", Mp4TestSampleEntries.Audio("ac-3", Stereo, Rate, 0));
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(track.Kind).IsEqualTo(MediaTrackKind.Audio);
    }

    /// <summary>Checks that a sample description without an entry gives an unknown audio track whatever the handler.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_NoSampleEntry_IsUnknownAudio()
    {
        var track = Describe("vide", []);
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(track.Kind).IsEqualTo(MediaTrackKind.Audio);
    }

    /// <summary>Checks that visual entries with a configuration box give their codec and carry the box content.</summary>
    /// <param name="type">The sample entry type.</param>
    /// <param name="configurationType">The configuration box type.</param>
    /// <param name="expected">The codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("avc1", "avcC", MediaCodec.H264)]
    [Arguments("avc3", "avcC", MediaCodec.H264)]
    [Arguments("hvc1", "hvcC", MediaCodec.H265)]
    [Arguments("hev1", "hvcC", MediaCodec.H265)]
    [Arguments("av01", "av1C", MediaCodec.Av1)]
    [Arguments("vp08", "vpcC", MediaCodec.Vp8)]
    [Arguments("vp09", "vpcC", MediaCodec.Vp9)]
    [Arguments("s263", "d263", MediaCodec.H263)]
    public async Task Describe_VisualEntry_GivesCodecAndConfiguration(string type, string configurationType, MediaCodec expected)
    {
        var track = Describe("vide", Mp4TestSampleEntries.Video(type, Width, Height, Mp4TestBoxes.Box(configurationType, Triplet)));
        await Assert.That(track.Codec).IsEqualTo(expected);
        await Assert.That(track.Width).IsEqualTo(Width);
        await Assert.That(track.Height).IsEqualTo(Height);
        await Assert.That(track.Configuration.ToArray().SequenceEqual(Triplet)).IsTrue();
    }

    /// <summary>Checks that a visual entry whose configuration box is missing or empty is not recognised.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_VisualEntryWithoutConfiguration_IsUnknown()
    {
        var missing = Describe("vide", Mp4TestSampleEntries.Video("avc1", Width, Height));
        var empty = Describe("vide", Mp4TestSampleEntries.Video("avc1", Width, Height, Mp4TestBoxes.Box("avcC")));
        var unknown = Describe("vide", Mp4TestSampleEntries.Video("xxxx", Width, Height));
        await Assert.That(missing.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(empty.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(unknown.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(unknown.Width).IsEqualTo(Width);
    }

    /// <summary>Checks that a JPEG visual entry has a codec and no configuration, and that a short visual entry has neither.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_JpegAndShortVisualEntries_GiveCodecOrNothing()
    {
        var jpeg = Describe("vide", Mp4TestSampleEntries.Video("jpeg", Width, Height));
        var tooShort = Describe("vide", Mp4TestBoxes.Box("avc1", Mp4TestBoxes.Zeros(Padding)));
        await Assert.That(jpeg.Codec).IsEqualTo(MediaCodec.MotionJpeg);
        await Assert.That(jpeg.Configuration.IsEmpty).IsTrue();
        await Assert.That(tooShort.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(tooShort.Width).IsEqualTo(0);
    }

    /// <summary>Checks that a JPEG 2000 entry carries every box after the visual fields as its configuration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_Mjp2Entry_CarriesTheBoxes()
    {
        var track = Describe("vide", Mp4TestSampleEntries.Video("mjp2", Width, Height, Mp4TestBoxes.Box("jp2h", Triplet)));
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.MotionJpeg2000);
        await Assert.That(track.Configuration.Length).IsEqualTo(Mp4TestBoxes.Box("jp2h", Triplet).Length);
    }

    /// <summary>Checks that QuickTime Motion JPEG entries give a configuration, with and without their optional atoms.</summary>
    /// <param name="type">The sample entry type, mjpa or mjpb.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mjpa")]
    [Arguments("mjpb")]
    public async Task Describe_QuickTimeMotionJpeg_GivesAFieldConfiguration(string type)
    {
        var bare = Describe("vide", Mp4TestSampleEntries.Video(type, Width, Height));
        var fields = Describe("vide", Mp4TestSampleEntries.Video(type, Width, Height, Mp4TestBoxes.Box("fiel", FieldPair)));
        await Assert.That(bare.Codec).IsEqualTo(MediaCodec.MotionJpeg);
        await Assert.That(fields.Codec).IsEqualTo(MediaCodec.MotionJpeg);
        await Assert.That(fields.Configuration.Length).IsEqualTo(bare.Configuration.Length);
        await Assert.That(fields.Configuration.Span.StartsWith(System.Text.Encoding.ASCII.GetBytes(type))).IsTrue();
    }

    /// <summary>Checks that a QuickTime Motion JPEG entry with an invalid field atom stops the file from opening.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_InvalidMotionJpegFieldAtom_ReturnsNull()
    {
        var subject = new Mp4TestTrack("vide", Mp4TestSampleEntries.Video("mjpa", Width, Height, Mp4TestBoxes.Box("fiel", InvalidFieldAtom)));
        using var container = MediaContainers.Open(new MemoryStream(Mp4TestFile.Build(subject, Companion())));
        await Assert.That(container).IsNull();
    }

    /// <summary>Checks the MPEG-4 visual entry, which keeps the decoder specific information of its elementary stream descriptor.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Describe_Mpeg4VisualEntry_KeepsTheDecoderSpecificInformation()
    {
        byte[] layer = [0x00, 0x00, 0x01, 0x20];
        var good = Describe("vide", Mp4TestSampleEntries.Video("mp4v", Width, Height, Mp4TestSampleEntries.ElementaryStream(VisualObject, layer)));
        var noInformation = Describe("vide", Mp4TestSampleEntries.Video("mp4v", Width, Height, Mp4TestSampleEntries.ElementaryStream(VisualObject, null)));
        var wrongObject = Describe("vide", Mp4TestSampleEntries.Video("mp4v", Width, Height, Mp4TestSampleEntries.ElementaryStream(AacObject, layer)));
        var noBox = Describe("vide", Mp4TestSampleEntries.Video("mp4v", Width, Height));
        await Assert.That(good.Codec).IsEqualTo(MediaCodec.Mpeg4Visual);
        await Assert.That(good.Configuration.ToArray().SequenceEqual(layer)).IsTrue();
        await Assert.That(noInformation.Codec).IsEqualTo(MediaCodec.Mpeg4Visual);
        await Assert.That(noInformation.Configuration.IsEmpty).IsTrue();
        await Assert.That(wrongObject.Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(noBox.Codec).IsEqualTo(MediaCodec.Unknown);
    }

    /// <summary>Checks the timed text handlers and the sample entry type that makes text readable.</summary>
    /// <param name="handler">The handler type.</param>
    /// <param name="type">The sample entry type.</param>
    /// <param name="expected">The codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("text", "tx3g", MediaCodec.Text)]
    [Arguments("sbtl", "tx3g", MediaCodec.Text)]
    [Arguments("subt", "tx3g", MediaCodec.Text)]
    [Arguments("text", "stpp", MediaCodec.Unknown)]
    [Arguments("meta", "tx3g", MediaCodec.Unknown)]
    public async Task Describe_TextHandlers_ReadOnlyTx3g(string handler, string type, MediaCodec expected)
    {
        var track = Describe(handler, Mp4TestBoxes.Box(type, Mp4TestBoxes.Zeros(Padding)));
        await Assert.That(track.Kind).IsEqualTo(MediaTrackKind.Caption);
        await Assert.That(track.Codec).IsEqualTo(expected);
    }

    /// <summary>Checks that a timed text sample gives its text, cut to the sample when the length field is too large.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_TextSample_GivesTheTextWithinTheSample()
    {
        var text = new Mp4TestTrack("text", Mp4TestBoxes.Box("tx3g", Mp4TestBoxes.Zeros(Padding))) { Sizes = [TextSampleSize, 1] };
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(Mp4TestFile.Build(text, Companion()))));
        var packet = new MediaPacket();
        var texts = new List<int>();
        while (container.ReadPacket(packet))
        {
            if (container.Tracks[packet.Track].Codec == MediaCodec.Text)
            {
                texts.Add(packet.Data.Length);
            }
        }

        await Assert.That(texts.Count).IsEqualTo(TextSamples);
        await Assert.That(texts[0]).IsEqualTo(TextLength);
        await Assert.That(texts[1]).IsEqualTo(0);
    }

    /// <summary>Makes a track that opens, so a file holds a sample even when the track under test has none.</summary>
    /// <returns>The track.</returns>
    private static Mp4TestTrack Companion() =>
        new("soun", Mp4TestSampleEntries.Audio("mp4a", Stereo, Rate, 0, Mp4TestSampleEntries.ElementaryStream(AacObject, AacSpecific))) { Identifier = CompanionIdentifier };

    /// <summary>Opens a file holding the track under test and a track that opens, and gives the first track.</summary>
    /// <param name="handler">The handler type of the track under test.</param>
    /// <param name="entry">Its sample entry.</param>
    /// <returns>The track as the reader describes it.</returns>
    private static MediaTrack Describe(string handler, byte[] entry)
    {
        var subject = new Mp4TestTrack(handler, entry);
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(Mp4TestFile.Build(subject, Companion()))));
        return container.Tracks[0];
    }
}
