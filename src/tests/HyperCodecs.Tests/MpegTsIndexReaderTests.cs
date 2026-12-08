// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;
using HyperCodecs.Containers.MpegProgram;
using HyperCodecs.Containers.MpegTs;
using static HyperCodecs.Tests.MpegTsTestStreams;

namespace HyperCodecs.Tests;

/// <summary>Checks how the transport stream reader handles program tables, packetized elementary stream packets and elementary streams that are odd or damaged.</summary>
public sealed class MpegTsIndexReaderTests
{
    /// <summary>The MPEG-1 video stream type.</summary>
    private const int Mpeg1Video = 0x01;

    /// <summary>The MPEG-2 audio stream type, which carries MPEG audio of any layer.</summary>
    private const int Mpeg2Audio = 0x04;

    /// <summary>The AAC stream type.</summary>
    private const int AudioDataTransportStreamAac = 0x0F;

    /// <summary>The H.264 stream type.</summary>
    private const int H264 = 0x1B;

    /// <summary>A stream type this library does not read: AC-3.</summary>
    private const int Ac3 = 0x81;

    /// <summary>The most streams the reader takes from a program map table.</summary>
    private const int MostStreams = MpegTsDemuxer.MostStreams;

    /// <summary>The 90 kHz ticks between two pictures at 25 a second.</summary>
    private const long PictureTicks = 3_600;

    /// <summary>The 90 kHz ticks the test streams start at.</summary>
    private const long FirstTicks = 126_000;

    /// <summary>The ticks of a second.</summary>
    private const double TicksPerSecond = 90_000;

    /// <summary>The largest difference allowed between two times.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The MPEG-1 fixture.</summary>
    private const string Mpeg1Fixture = "ts-mpeg1";

    /// <summary>The H.264 and AAC fixture.</summary>
    private const string H264Fixture = "ts-h264-aac";

    /// <summary>The bytes of an audio data transport stream header without a cyclic redundancy check.</summary>
    private const int AudioDataTransportStreamHeaderLength = 7;

    /// <summary>The first byte after the sync byte of an audio data transport stream header: MPEG-4, no cyclic redundancy check.</summary>
    private const byte AudioDataTransportStreamSecond = 0xF1;

    /// <summary>The third byte of an audio data transport stream header: AAC LC at 44.1 kHz.</summary>
    private const byte AudioDataTransportStreamProfileAndRate = 0x50;

    /// <summary>The bits of the fourth byte of an audio data transport stream header that hold one channel.</summary>
    private const byte AudioDataTransportStreamOneChannel = 0x40;

    /// <summary>The bits of the frame length in the fourth byte.</summary>
    private const int AudioDataTransportStreamLengthHighShift = 11;

    /// <summary>The bits of the frame length in the fifth byte.</summary>
    private const int AudioDataTransportStreamLengthMiddleShift = 3;

    /// <summary>The mask of the frame length bits in the sixth byte.</summary>
    private const int AudioDataTransportStreamLengthLowMask = 7;

    /// <summary>The shift of the frame length bits in the sixth byte.</summary>
    private const int AudioDataTransportStreamLengthLowShift = 5;

    /// <summary>The buffer fullness bits of the sixth byte.</summary>
    private const byte AudioDataTransportStreamFullnessHigh = 0x1F;

    /// <summary>The last byte of an audio data transport stream header: buffer fullness and one raw block.</summary>
    private const byte AudioDataTransportStreamLast = 0xFC;

    /// <summary>The table identifier of a program map section.</summary>
    private const int MapTableIdentifier = 0x02;

    /// <summary>The length of a layer 2 frame of the test header: 160 kilobits a second at 44.1 kHz.</summary>
    private const int LayerTwoFrameLength = 522;

    /// <summary>The sample rate of the layer 2 test header.</summary>
    private const int LayerTwoSampleRate = 44_100;

    /// <summary>The bytes of a packetized elementary stream header before its optional fields.</summary>
    private const int FixedPacketizedElementaryStreamLength = 9;

    /// <summary>The offset in a packetized elementary stream packet of its header data length.</summary>
    private const int HeaderDataLengthAt = FixedPacketizedElementaryStreamLength - 1;

    /// <summary>The bits a byte holds.</summary>
    private const int ByteBits = 8;

    /// <summary>The offset in a table payload of the section length's high byte, after the pointer field and the table identifier.</summary>
    private const int SectionLengthAt = 2;

    /// <summary>The high bits of the longest section length.</summary>
    private const byte LongestSectionHigh = 0x0F;

    /// <summary>The offset in a packet of its adaptation field length.</summary>
    private const int AdaptationLengthAt = 4;

    /// <summary>The offset in an audio data transport stream header of the byte holding the low channel bits.</summary>
    private const int AudioDataTransportStreamChannelAt = 3;

    /// <summary>The packetized elementary stream header data length that, with the nine fixed bytes, fills a whole transport packet payload.</summary>
    private const int FillingHeaderData = 175;

    /// <summary>Two pictures or frames.</summary>
    private const int TwoPictures = 2;

    /// <summary>Three frames.</summary>
    private const int ThreeFrames = 3;

    /// <summary>Gets program association entries that only make sense in another table.</summary>
    private static ReadOnlySpan<byte> AssociationEntries => [0x00, 0x01, 0x10, 0x00];

    /// <summary>Gets a program association entry for program 0, the network information table.</summary>
    private static ReadOnlySpan<byte> NetworkOnlyEntries => [0x00, 0x00, 0x00, 0x10];

    /// <summary>Gets four zero bytes of entries.</summary>
    private static ReadOnlySpan<byte> NoEntries => [0x00, 0x00, 0x00, 0x00];

    /// <summary>Gets a single byte, too short for a program map table.</summary>
    private static ReadOnlySpan<byte> ShortEntries => [0x00];

    /// <summary>Gets bytes that are not a packetized elementary stream packet or a frame.</summary>
    private static ReadOnlySpan<byte> NotPacketizedElementaryStream => [0x09, 0x09, 0x09];

    /// <summary>Gets a payload long enough for a packetized elementary stream packet start but without the start code.</summary>
    private static ReadOnlySpan<byte> NoStartCode => [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07];

    /// <summary>Gets a start code too short to be a packetized elementary stream packet.</summary>
    private static ReadOnlySpan<byte> StartCodeOnly => [0x00, 0x00, 0x01];

    /// <summary>Gets a video packetized elementary stream packet header whose scrambling bits are set.</summary>
    private static ReadOnlySpan<byte> ScrambledPacketizedElementaryStream => [0x00, 0x00, 0x01, 0xE0, 0x00, 0x00, 0xB0, 0x00, 0x00];

    /// <summary>Gets an MPEG video sequence header with no size, rate or aspect ratio.</summary>
    private static ReadOnlySpan<byte> EmptySequenceHeader => [0x00, 0x00, 0x01, 0xB3, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    /// <summary>Gets four bytes, the first two in one piece of a stream and the last two in another far away.</summary>
    private static ReadOnlySpan<byte> SpreadBytes => [0x01, 0x02, 0x03, 0x04];

    /// <summary>Gets the MPEG video sequence end code.</summary>
    private static ReadOnlySpan<byte> SequenceEnd => [0x00, 0x00, 0x01, 0xB7];

    /// <summary>Gets an MPEG audio layer 2 frame header: MPEG-1, 160 kbit/s, 44.1 kHz.</summary>
    private static ReadOnlySpan<byte> LayerTwoHeader => [0xFF, 0xFD, 0x90, 0xC0];

    /// <summary>Gets a coded slice of an H.264 picture that is not an instantaneous decoder refresh picture, with no parameter sets.</summary>
    private static ReadOnlySpan<byte> SliceOnly => [0, 0, 0, 1, 0x41, 0x9A, 0x00, 0x10];

    /// <summary>Checks that files that do not start with three synced packets are not taken as transport streams.</summary>
    /// <param name="packets">The whole packets in the file.</param>
    /// <param name="brokenPacket">The packet whose sync byte is cleared, or -1 for none.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, -1)]
    [Arguments(2, -1)]
    [Arguments(3, 2)]
    [Arguments(3, 1)]
    public async Task TryOpen_NotSynced_IsNull(int packets, int brokenPacket)
    {
        var file = Join([.. Enumerable.Range(0, packets).Select(static _ => Association())]);
        if (brokenPacket >= 0)
        {
            file[brokenPacket * PacketSize] = 0;
        }

        await Assert.That(Open(file)).IsNull();
    }

    /// <summary>Checks that a file whose tables never give a readable program map is not opened.</summary>
    /// <param name="name">Which table is missing or damaged.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("no association table")]
    [Arguments("association table of another kind")]
    [Arguments("association table cut short")]
    [Arguments("association table with only the network")]
    [Arguments("empty association payload")]
    [Arguments("map table of another kind")]
    [Arguments("map table too short")]
    public async Task TryOpen_NoReadableProgramMap_IsNull(string name)
    {
        var video = Video(Mpeg1Pictures(), true);
        var map = Map(new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier));
        byte[][] tables = name switch
        {
            "no association table" => [map],
            "association table of another kind" => [Packet(0, true, Section(MapTableIdentifier, AssociationEntries), false), map],
            "association table cut short" => [CutAssociation(), map],
            "association table with only the network" => [Packet(0, true, Section(0, NetworkOnlyEntries), false), map],
            "empty association payload" => [Packet(0, true, [], false), map],
            "map table of another kind" => [Association(), Packet(MapPacketIdentifier, true, Section(0, NoEntries), false)],
            _ => [Association(), Packet(MapPacketIdentifier, true, Section(MapTableIdentifier, ShortEntries), false)],
        };

        await Assert.That(Open(Join([.. tables, video, Association()]))).IsNull();
    }

    /// <summary>
    /// Checks the program tables: repeated tables are passed over, streams of types this library does not read, streams with no
    /// packets and a second listing of one packet identifier are left out, and a stream type is named whatever packets follow.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ProgramTables_KeepOnlyReadableStreamsWithData()
    {
        var map = Map(
            new MpegTsTestStream(Ac3, SecondPacketIdentifier),
            new MpegTsTestStream(H264, SecondPacketIdentifier + 1),
            new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier),
            new MpegTsTestStream(Mpeg2Audio, FirstPacketIdentifier));
        var file = Join(
            Association(),
            map,
            Video(Mpeg1Pictures(), true),
            Association(),
            Map(new MpegTsTestStream(H264, FirstPacketIdentifier)),
            Packet(SecondPacketIdentifier, true, NotPacketizedElementaryStream, false));
        using var container = Open(file);
        await Assert.That(Required.Value(container).Tracks.Count).IsEqualTo(1);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Mpeg1Video);
    }

    /// <summary>Checks that only the first 32 streams of a program map table are read.</summary>
    /// <param name="dataStream">The stream, counted from 0, that is given packets.</param>
    /// <param name="opens">Whether the file opens.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MostStreams - 1, true)]
    [Arguments(MostStreams, false)]
    public async Task Read_MoreThan32Streams_ReadsTheFirst32(int dataStream, bool opens)
    {
        var streams = Enumerable.Range(0, MostStreams + 1).Select(static stream => new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier + stream)).ToArray();
        var file = Join(Association(), BareMap(streams), Video(Mpeg1Pictures(), true, FirstPacketIdentifier + dataStream));
        using var container = Open(file);
        await Assert.That(container is not null).IsEqualTo(opens);
    }

    /// <summary>Checks that a packet that has lost its sync byte ends the file, keeping the two pictures before it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SyncLost_EndsTheFile()
    {
        var pictures = Mpeg1Pictures();
        var broken = Association();
        broken[0] = 0;
        var file = Join(Association(), Map(new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier)), Video(pictures[..TwoPictures], true), broken, Video(pictures[TwoPictures..], false));
        using var container = Open(file);
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(TwoPictures);
    }

    /// <summary>Checks that an adaptation field longer than its packet ends the file.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_AdaptationFieldTooLong_EndsTheFile()
    {
        var pictures = Mpeg1Pictures();
        var broken = Packet(FirstPacketIdentifier, false, NotPacketizedElementaryStream, false);
        broken[AdaptationLengthAt] = byte.MaxValue;
        var file = Join(Association(), Map(new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier)), Video(pictures[..TwoPictures], true), broken, Video(pictures[TwoPictures..], false));
        using var container = Open(file);
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(TwoPictures);
    }

    /// <summary>
    /// Checks packetized elementary stream packets that cannot be read: a payload start without a start code, or with a scrambled header, drops that packet
    /// and the transport packets that continue it; packets with only an adaptation field add nothing.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnreadablePacketizedElementaryStreamPackets_AreDropped()
    {
        var pictures = Mpeg1Pictures();
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier)),
            Packet(FirstPacketIdentifier, true, NoStartCode, false),
            Packet(FirstPacketIdentifier, false, NotPacketizedElementaryStream, false),
            Packet(FirstPacketIdentifier, true, StartCodeOnly, false),
            Packet(FirstPacketIdentifier, true, ScrambledPacketizedElementaryStream, false),
            Packet(FirstPacketIdentifier, false, NotPacketizedElementaryStream, false),
            Video(pictures, true),
            Packet(FirstPacketIdentifier, false, [], true));
        using var container = Open(file);
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(pictures.Count);
    }

    /// <summary>
    /// Checks a packetized elementary stream header that fills its whole first transport packet: its timestamp goes with the first bytes in the next one, and
    /// the empty packetized elementary stream packet before it adds no access unit.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PacketizedElementaryStreamHeaderFillsThePacket_TimesTheNextBytes()
    {
        var units = H264Units();
        const long Later = FirstTicks + PictureTicks;
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(H264, FirstPacketIdentifier)),
            Packet(FirstPacketIdentifier, true, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, []), false),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, units[0]), true),
            Packet(FirstPacketIdentifier, true, FillingPacketizedElementaryStream(Later), false),
            Continue(FirstPacketIdentifier, units[1]));
        using var container = Open(file);
        var packets = ReadAll(Required.Value(container));
        await Assert.That(packets.Count).IsEqualTo(TwoPictures);
        await Assert.That(packets[1].Time).IsEqualTo(PictureTicks / TicksPerSecond).Within(Tolerance);
        await Assert.That(packets[1].Length).IsEqualTo(units[1].Length);
    }

    /// <summary>
    /// Checks H.264 timing and key frames: a unit without a timestamp keeps the time before it, a random access flag makes a key
    /// frame, an empty network abstraction layer unit is passed over, and pictures that share a time have no duration.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_H264Units_TimeAndKeyFromTheirPacketizedElementaryStream()
    {
        var units = H264Units();
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(H264, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, units[0]), false),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, null, [.. StartCodeOnly, .. units[1]]), true));
        using var container = Open(file);
        var packets = ReadAll(Required.Value(container));
        await Assert.That(packets.Select(static packet => packet.Time)).IsEquivalentTo([0.0, 0.0]);
        await Assert.That(packets.TrueForAll(static packet => packet.IsKey)).IsTrue();
        await Assert.That(packets[0].Duration).IsEqualTo(0);
    }

    /// <summary>Checks that an H.264 stream with no sequence parameter set, or none in a readable state, gives no track.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_H264WithoutSequenceSet_HasNoTrack()
    {
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(H264, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, SliceOnly), true));
        await Assert.That(Open(file)).IsNull();
    }

    /// <summary>
    /// Checks MPEG video: a stream without a sequence header gives no track, a damaged stream is left out while the program's other
    /// streams are read, and a stream whose only timestamp follows its last picture keeps the elementary reader's times.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MpegVideoWithoutHeaderOrDamaged_IsLeftOut()
    {
        var pictures = Mpeg1Pictures();
        var noHeader = Join(
            Association(),
            Map(new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, NoStartCode), true));
        await Assert.That(Open(noHeader)).IsNull();

        byte[] damaged = [.. EmptySequenceHeader, .. pictures[1]];
        var withSound = Join(
            Association(),
            Map(new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier), new MpegTsTestStream(AudioDataTransportStreamAac, SecondPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, damaged), true),
            Split(SecondPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, FirstTicks, AudioDataTransportStreamFrames(1)), false));
        using var container = Open(withSound);
        await Assert.That(Required.Value(container).Tracks.Count).IsEqualTo(1);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Aac);

        var untimed = Join(
            Association(),
            Map(new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, null, Join([.. pictures])), true),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, SequenceEnd), false));
        using var plain = Open(untimed);
        await Assert.That(ReadAll(Required.Value(plain)).Count).IsEqualTo(pictures.Count);
    }

    /// <summary>
    /// Checks sound: bytes that are not a frame are passed over to the next packetized elementary stream packet, a frame longer than the stream ends it, and a
    /// frame header with no channels is not a frame.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DamagedAudio_ResumesAtTheNextPacketizedElementaryStream()
    {
        var frames = AudioDataTransportStreamFrames(TwoPictures);
        var noChannels = AudioDataTransportStreamFrames(1);
        noChannels[AudioDataTransportStreamChannelAt] &= byte.MaxValue >> 2;
        var cut = AudioDataTransportStreamFrames(1)[..^1];
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(AudioDataTransportStreamAac, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, FirstTicks, Join(NotPacketizedElementaryStream.ToArray(), frames)), false),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, null, noChannels), false),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, null, frames), false),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, null, cut), false));
        using var container = Open(file);
        var packets = ReadAll(Required.Value(container));
        await Assert.That(packets.Count).IsEqualTo(TwoPictures);
        await Assert.That(packets.TrueForAll(static packet => packet.IsKey)).IsTrue();
    }

    /// <summary>
    /// Checks MPEG video whose first timestamped packetized elementary stream packet holds only the sequence header: the clock is taken from the next
    /// timestamped picture, past the untimed one, and pictures keep their order and spacing.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MpegVideoTimestampBeforePicture_TimesFromTheNextPicture()
    {
        var pictures = Mpeg1Pictures();
        var first = pictures[0];
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(Mpeg1Video, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, first.AsSpan(0, EmptySequenceHeader.Length)), true),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, null, first.AsSpan(EmptySequenceHeader.Length)), false),
            Video(pictures[1..], false));
        using var container = Open(file);
        var packets = ReadAll(Required.Value(container));
        await Assert.That(packets.Count).IsEqualTo(pictures.Count);
        await Assert.That(packets[1].Time - packets[0].Time).IsEqualTo(PictureTicks / TicksPerSecond).Within(Tolerance);
    }

    /// <summary>Checks MP3 with bytes before its first frame and no timestamps: the bytes are passed over and the sound starts at 0.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Mp3WithoutTimestamps_StartsAtZero()
    {
        var frames = TrackPackets("ts-mpeg2-mp3", 1);
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(Mpeg2Audio, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, null, NotPacketizedElementaryStream), false),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, null, Join(frames[0], frames[1])), false));
        using var container = Open(file);
        var packets = ReadAll(Required.Value(container));
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(MediaCodec.Mp3);
        await Assert.That(packets.Count).IsEqualTo(TwoPictures);
        await Assert.That(packets[0].Time).IsEqualTo(0);
    }

    /// <summary>Checks that a packet shorter than 188 bytes has no header, and that a pointer field past the payload gives no table.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_ShortPacketOrPointerPastPayload_Fails()
    {
        await Assert.That(MpegTsPacketHeader.TryRead(Association().AsSpan(1), out _)).IsFalse();
        await Assert.That(MpegTsProgramTableReader.ReadMapPacketIdentifier(NotPacketizedElementaryStream)).IsEqualTo(-1);
    }

    /// <summary>Checks that MPEG audio of layer 2 gives an MP2 track with the rate and channels of its header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MpegAudioLayerTwo_HasAnMp2Track()
    {
        var frame = new byte[LayerTwoFrameLength];
        LayerTwoHeader.CopyTo(frame);
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(Mpeg2Audio, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, FirstTicks, Join(frame, frame)), false));
        using var container = Open(file);
        var packets = ReadAll(Required.Value(container));
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(MediaCodec.Mp2);
        await Assert.That(container.Tracks[0].SampleRate).IsEqualTo(LayerTwoSampleRate);
        await Assert.That(container.Tracks[0].Channels).IsEqualTo(1);
        await Assert.That(packets.Count).IsEqualTo(TwoPictures);
    }

    /// <summary>Checks that a frame of another layer than the first frame's is passed over, because one decoder reads the whole track.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MpegAudioWithAFrameOfAnotherLayer_PassesItOver()
    {
        var frames = TrackPackets("ts-mpeg2-mp3", 1);
        var other = new byte[LayerTwoFrameLength];
        LayerTwoHeader.CopyTo(other);
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(Mpeg2Audio, FirstPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, FirstTicks, frames[0]), false),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, null, other), false),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(AudioStreamIdentifier, null, frames[1]), false));
        using var container = Open(file);
        var packets = ReadAll(Required.Value(container));
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(MediaCodec.Mp3);
        await Assert.That(packets.Count).IsEqualTo(TwoPictures);
    }

    /// <summary>Checks that sound alone seeks on its own packets, and that a read past a file cut after opening fails.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_FileCutAfterOpening_Fails()
    {
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(AudioDataTransportStreamAac, FirstPacketIdentifier)),
            Split(
                FirstPacketIdentifier,
                PacketizedElementaryStream(AudioStreamIdentifier, FirstTicks, AudioDataTransportStreamFrames(ThreeFrames)),
                false));
        var stream = new MemoryStream();
        stream.Write(file);
        stream.Position = 0;
        using var container = Required.Value(MpegTsContainer.TryOpen(stream));
        await Assert.That(container.Seek(TimeSpan.FromSeconds(1))).IsTrue();
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsGreaterThan(0);
        _ = container.Seek(TimeSpan.Zero);
        stream.SetLength((PacketSize * TwoPictures) + 1);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(packet.Length).IsEqualTo(0);
    }

    /// <summary>Checks that a read past the end of a track's pieces fails rather than reading another stream's bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_PastTheLastPiece_Fails()
    {
        MpegProgramVideoSegment[] segments = [new(0, 0, TwoPictures, null)];
        await using var source = new MemoryStream(NotPacketizedElementaryStream.ToArray());
        var buffer = new byte[ThreeFrames];
        var scratch = Array.Empty<byte>();
        await Assert.That(MpegTsSegments.CopyRange(source, segments, 0, buffer, ref scratch)).IsFalse();
        MpegTsSegments.ReturnScratch(scratch);
    }

    /// <summary>
    /// Checks pieces spread wider than one range read: they are read one at a time and give the same bytes, and a file that ends
    /// before the last piece fails the read.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyRange_PiecesFarApart_ReadsEachPiece()
    {
        const long FarOffset = MpegTsSegments.LongestRangeRead + 1L;
        MpegProgramVideoSegment[] segments = [new(0, 0, TwoPictures, null), new(FarOffset, TwoPictures, TwoPictures, null)];
        var file = new byte[FarOffset + TwoPictures];
        SpreadBytes[..TwoPictures].CopyTo(file);
        SpreadBytes[TwoPictures..].CopyTo(file.AsSpan((int)FarOffset));
        var scratch = Array.Empty<byte>();
        var buffer = new byte[SpreadBytes.Length];
        await using (var source = new MemoryStream(file))
        {
            await Assert.That(MpegTsSegments.CopyRange(source, segments, 1, buffer.AsSpan(0, ThreeFrames), ref scratch)).IsTrue();
        }

        await Assert.That(buffer[..ThreeFrames]).IsEquivalentTo(SpreadBytes[1..].ToArray());
        await using var cut = new MemoryStream(file[..^1]);
        await Assert.That(MpegTsSegments.CopyRange(cut, segments, 0, buffer, ref scratch)).IsFalse();
        await Assert.That(scratch.Length).IsEqualTo(0);
    }

    /// <summary>Checks that the reader stops when it is cancelled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Cancelled_Throws()
    {
        var file = Join(
            Association(),
            Map(new MpegTsTestStream(H264, FirstPacketIdentifier), new MpegTsTestStream(Mpeg1Video, SecondPacketIdentifier)),
            Split(FirstPacketIdentifier, PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks, H264Units()[0]), true));
        await using var source = new MemoryStream(file);
        var window = new FileWindow(source);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        try
        {
            await Assert.That(() => MpegTsIndexReader.Read(window, source, 0, cancellation.Token)).Throws<OperationCanceledException>();
        }
        finally
        {
            window.Release();
        }
    }

    /// <summary>Checks that both MPEG audio stream types are named MP3, and that other types are not read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CodecOf_StreamTypes_NameTheCoding()
    {
        await Assert.That(MpegTsStreamTypes.CodecOf(MpegTsStreamTypes.Mpeg1Audio)).IsEqualTo(MediaCodec.Mp3);
        await Assert.That(MpegTsStreamTypes.CodecOf(MpegTsStreamTypes.Mpeg2Audio)).IsEqualTo(MediaCodec.Mp3);
        await Assert.That(MpegTsStreamTypes.CodecOf(Ac3)).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(MpegTsStreamTypes.CodecOf(MpegTsStreamTypes.Mpeg1Video)).IsEqualTo(MediaCodec.Mpeg1Video);
        await Assert.That(MpegTsStreamTypes.CodecOf(MpegTsStreamTypes.Mpeg2Video)).IsEqualTo(MediaCodec.Mpeg2Video);
        await Assert.That(MpegTsStreamTypes.CodecOf(MpegTsStreamTypes.AudioDataTransportStreamAac)).IsEqualTo(MediaCodec.Aac);
        await Assert.That(MpegTsStreamTypes.CodecOf(MpegTsStreamTypes.Mpeg4Visual)).IsEqualTo(MediaCodec.Mpeg4Visual);
        await Assert.That(MpegTsStreamTypes.CodecOf(MpegTsStreamTypes.H264)).IsEqualTo(MediaCodec.H264);
    }

    /// <summary>Opens a file as a transport stream.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The container, or <see langword="null"/>.</returns>
    private static MpegTsContainer? Open(byte[] file) => MpegTsContainer.TryOpen(new MemoryStream(file));

    /// <summary>Reads every packet.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The packets' tracks, times, durations, lengths and key flags.</returns>
    private static List<MpegTsTestPacket> ReadAll(MediaContainer container)
    {
        var packets = new List<MpegTsTestPacket>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            packets.Add(new(packet.Track, packet.Time, packet.Duration, packet.Length, packet.IsKey));
        }

        return packets;
    }

    /// <summary>Gets the MPEG-1 fixture's pictures.</summary>
    /// <returns>The pictures.</returns>
    private static List<byte[]> Mpeg1Pictures() => TrackPackets(Mpeg1Fixture, 0);

    /// <summary>Gets the H.264 fixture's access units, the first with its parameter sets.</summary>
    /// <returns>The access units.</returns>
    private static List<byte[]> H264Units() => TrackPackets(H264Fixture, 0);

    /// <summary>Makes audio data transport stream frames from the H.264 fixture's raw AAC frames.</summary>
    /// <param name="count">The frames.</param>
    /// <returns>The frames, joined.</returns>
    private static byte[] AudioDataTransportStreamFrames(int count)
    {
        var raw = TrackPackets(H264Fixture, 1);
        var output = new List<byte>();
        foreach (var frame in raw.Take(count))
        {
            var length = frame.Length + AudioDataTransportStreamHeaderLength;
            output.AddRange([
                byte.MaxValue,
                AudioDataTransportStreamSecond,
                AudioDataTransportStreamProfileAndRate,
                (byte)(AudioDataTransportStreamOneChannel | (length >> AudioDataTransportStreamLengthHighShift)),
                (byte)(length >> AudioDataTransportStreamLengthMiddleShift),
                (byte)(((length & AudioDataTransportStreamLengthLowMask) << AudioDataTransportStreamLengthLowShift) | AudioDataTransportStreamFullnessHigh),
                AudioDataTransportStreamLast]);
            output.AddRange(frame);
        }

        return [.. output];
    }

    /// <summary>Makes the transport packets of a video stream, one timed packetized elementary stream packet a picture.</summary>
    /// <param name="pictures">The pictures.</param>
    /// <param name="randomAccess">Whether to mark the first picture as a random access point.</param>
    /// <returns>The packets.</returns>
    private static byte[] Video(List<byte[]> pictures, bool randomAccess) => Video(pictures, randomAccess, FirstPacketIdentifier);

    /// <summary>Makes the transport packets of a video stream, one timed packetized elementary stream packet a picture.</summary>
    /// <param name="pictures">The pictures.</param>
    /// <param name="randomAccess">Whether to mark the first picture as a random access point.</param>
    /// <param name="packetIdentifier">The packet identifier.</param>
    /// <returns>The packets.</returns>
    private static byte[] Video(List<byte[]> pictures, bool randomAccess, int packetIdentifier) =>
        Join([.. pictures.Select((picture, index) => Split(
            packetIdentifier,
            PacketizedElementaryStream(VideoStreamIdentifier, FirstTicks + (index * PictureTicks), picture),
            randomAccess && index == 0))]);

    /// <summary>Makes a program map table without descriptors, so 33 streams fit in one packet.</summary>
    /// <param name="streams">The streams.</param>
    /// <returns>The packet.</returns>
    private static byte[] BareMap(MpegTsTestStream[] streams)
    {
        var body = new List<byte> { FirstPacketIdentifier >> ByteBits, FirstPacketIdentifier & byte.MaxValue, 0, 0 };
        foreach (var stream in streams)
        {
            body.AddRange([(byte)stream.StreamType, (byte)(stream.PacketIdentifier >> ByteBits), (byte)stream.PacketIdentifier, 0, 0]);
        }

        return Packet(MapPacketIdentifier, true, Section(MapTableIdentifier, [.. body]), false);
    }

    /// <summary>Makes a packetized elementary stream packet whose header, padded with stuffing, fills a whole transport packet payload.</summary>
    /// <param name="ticks">The presentation time.</param>
    /// <returns>The packetized elementary stream header.</returns>
    private static byte[] FillingPacketizedElementaryStream(long ticks)
    {
        var header = PacketizedElementaryStream(VideoStreamIdentifier, ticks, []);
        var stuffed = new byte[FixedPacketizedElementaryStreamLength + FillingHeaderData];
        header.CopyTo(stuffed, 0);
        stuffed[HeaderDataLengthAt] = FillingHeaderData;
        stuffed.AsSpan(header.Length).Fill(byte.MaxValue);
        return stuffed;
    }

    /// <summary>Makes a program association table packet whose section claims more bytes than the packet holds.</summary>
    /// <returns>The packet.</returns>
    private static byte[] CutAssociation()
    {
        var section = Section(0, NetworkOnlyEntries);
        section[SectionLengthAt] = LongestSectionHigh;
        section[SectionLengthAt + 1] = byte.MaxValue;
        return Packet(0, true, section, false);
    }
}
