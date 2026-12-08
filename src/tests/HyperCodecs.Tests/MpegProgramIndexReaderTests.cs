// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Containers;
using HyperCodecs.Containers.MpegProgram;
using HyperCodecs.Containers.MpegTs;
using HyperCodecs.Video.MpegVideo;
using static HyperCodecs.Tests.MpegProgramTestStreams;

namespace HyperCodecs.Tests;

/// <summary>Checks how the program stream reader handles packs, packets, maps and streams that are odd or damaged.</summary>
public sealed class MpegProgramIndexReaderTests
{
    /// <summary>The 90 kHz ticks between two pictures at 25 a second.</summary>
    private const long PictureTicks = 3_600;

    /// <summary>The 90 kHz ticks the test streams start at.</summary>
    private const long FirstTicks = 126_000;

    /// <summary>The ticks of a second.</summary>
    private const double TicksPerSecond = 90_000;

    /// <summary>The seconds between two pictures.</summary>
    private const double PictureSeconds = 0.04;

    /// <summary>The largest difference allowed between two times.</summary>
    private const double Tolerance = 1e-6;

    /// <summary>The period of the 33-bit clock.</summary>
    private const long ClockPeriod = 1L << 33;

    /// <summary>The MPEG-1 and layer 2 fixture.</summary>
    private const string Mpeg1Fixture = "ps-mpeg1-mp2";

    /// <summary>The MPEG-2 and layer 3 fixture.</summary>
    private const string Mp3Fixture = "ps-mpeg2-mp3";

    /// <summary>The H.264 fixture.</summary>
    private const string H264Fixture = "ps-h264-mp2";

    /// <summary>The pictures the tests keep of a fixture.</summary>
    private const int KeptPictures = 8;

    /// <summary>The access units the tests keep of the H.264 fixture.</summary>
    private const int KeptUnits = 6;

    /// <summary>Half of the kept pictures.</summary>
    private const int HalfPictures = KeptPictures / 2;

    /// <summary>Two pictures.</summary>
    private const int TwoPictures = 2;

    /// <summary>Two tracks.</summary>
    private const int TwoTracks = 2;

    /// <summary>Three tracks.</summary>
    private const int ThreeTracks = 3;

    /// <summary>The bytes of a pack header's start code and first byte, which a test keeps of a damaged pack.</summary>
    private const int CutPackBytes = 7;

    /// <summary>The bytes of the start code and length of a packet.</summary>
    private const int PacketPrefix = 6;

    /// <summary>The stuffing the longest MPEG-1 packet header has.</summary>
    private const int LongestMpeg1Stuffing = 16;

    /// <summary>More stuffing than an MPEG-1 packet header may have.</summary>
    private const int TooMuchStuffing = 17;

    /// <summary>The offset in a pack header of the byte that holds the markers.</summary>
    private const int PackMarkerAt = 6;

    /// <summary>The offset in an MPEG-2 pack header of the first stuffing byte.</summary>
    private const int StuffingAt = 14;

    /// <summary>The stuffing bytes of the pack the test breaks.</summary>
    private const int BrokenStuffing = 3;

    /// <summary>The reads of the file that the cancellation test cancels after, in turn: more than the reads opening a fixture takes.</summary>
    private const int CancellationSweep = 64;

    /// <summary>The bits of the packetized elementary stream header flags that scramble a packet.</summary>
    private const byte ScrambledFlags = 0xB0;

    /// <summary>The number of audio frames the tests keep.</summary>
    private const int KeptFrames = 5;

    /// <summary>Gets bytes that begin with a sequence header start code, as a bare MPEG video stream does.</summary>
    private static ReadOnlySpan<byte> SequenceStart => [0x00, 0x00, 0x01, 0xB3, 0x00, 0x00];

    /// <summary>Gets junk with no start code in it.</summary>
    private static ReadOnlySpan<byte> Junk => [0x13, 0x00, 0x00, 0x02, 0x00, 0x77];

    /// <summary>Gets a start code of a kind that cannot start a packet, as a lost stream may yield.</summary>
    private static ReadOnlySpan<byte> LostCode => [0x00, 0x00, 0x01, 0xB3, 0x00, 0x00, 0x00, 0x00];

    /// <summary>Gets an AC-3 packet payload: the first sub-stream and a few bytes.</summary>
    private static ReadOnlySpan<byte> Ac3Payload => [0x80, 0x01, 0x00, 0x02, 0x0B, 0x77];

    /// <summary>Gets a sub-picture packet payload.</summary>
    private static ReadOnlySpan<byte> SubPicturePayload => [0x20, 0x00, 0x01];

    /// <summary>Checks that files that are not program streams are not opened.</summary>
    /// <param name="length">The bytes of the file kept, from the start of the data below.</param>
    /// <param name="kind">Which file.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, "empty")]
    [Arguments(3, "short")]
    [Arguments(6, "sequence")]
    public async Task TryOpen_NotAProgramStream_IsNull(int length, string kind)
    {
        var data = kind == "short" ? Pack(true, 0) : SequenceStart.ToArray();
        await using var stream = new MemoryStream(data, 0, length);
        await Assert.That(MpegProgramContainer.TryOpen(stream)).IsNull();
        await Assert.That(stream.Position).IsEqualTo(0);
    }

    /// <summary>Checks that MPEG-1 and MPEG-2 packs, with and without stuffing, give the same pictures with the same times.</summary>
    /// <param name="mpeg2">Whether the packs are MPEG-2 packs.</param>
    /// <param name="stuffing">The stuffing bytes after each MPEG-2 pack header.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 0)]
    [Arguments(true, 1)]
    [Arguments(true, 7)]
    public async Task Read_PackKinds_GiveTheSamePictures(bool mpeg2, int stuffing)
    {
        var pictures = Mpeg1Pictures();
        using var container = Open(Join(Program(pictures, mpeg2, stuffing), End()));
        await AssertPicturesAsync(Required.Value(container), pictures);
    }

    /// <summary>Checks that a pack header that is invalid is passed over to the next pack.</summary>
    /// <param name="kind">How the header is broken.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("prefix")]
    [Arguments("markers")]
    [Arguments("stuffing bytes")]
    [Arguments("MPEG-1 markers")]
    public async Task Read_InvalidPackHeader_ResumesAtTheNextPack(string kind)
    {
        var pictures = Mpeg1Pictures();
        var broken = kind == "MPEG-1 markers" ? Pack(false, 0) : Pack(true, BrokenStuffing);
        broken[kind switch { "prefix" => StartCodeLength, "stuffing bytes" => StuffingAt, _ => PackMarkerAt }] = 0;

        var file = Join(Program(pictures[..TwoPictures], true, 0), broken, Packet(PaddingIdentifier, [0x01]), Program(pictures[TwoPictures..], false, 0));
        using var container = Open(file);
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(pictures.Count);
    }

    /// <summary>Checks that a file with only invalid packs is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_OnlyInvalidPacks_IsNull()
    {
        var broken = Pack(true, 0);
        broken[PackMarkerAt] = 0;
        await Assert.That(Open(Join(broken, broken))).IsNull();
    }

    /// <summary>Checks that the system header, padding, private stream 2, directory and streams of other kinds are skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PacketsThatCarryNoTrack_AreSkipped()
    {
        var pictures = Mpeg1Pictures();
        var skipped = Join(
            SystemHeader(),
            Padding(TwoPictures),
            Packet(PrivateStream2, [0x01, 0x02]),
            Packet(DirectoryIdentifier, [0x03]),
            Packet(EntitlementControlMessageIdentifier, [0x04]),
            Packet(ExtensionIdentifier, [0x05]),
            PacketizedElementaryStream(PrivateStream1, FirstTicks, Ac3Payload),
            PacketizedElementaryStream(PrivateStream1, FirstTicks, SubPicturePayload),
            Packet(PrivateStream1, [0x80, 0x00, 0x00]));
        var file = Join(Pack(), skipped, Program(pictures, true, 0), End());
        using var container = Open(file);
        await Assert.That(Required.Value(container).Tracks.Count).IsEqualTo(1);
        await AssertPicturesAsync(container, pictures);
    }

    /// <summary>Checks that the program end code ends the read, and that a program without one is read to the file's end.</summary>
    /// <param name="withEnd">Whether the end code comes after the first half of the pictures.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_ProgramEnd_EndsTheRead(bool withEnd)
    {
        var pictures = Mpeg1Pictures();
        var end = withEnd ? End() : [];
        var file = Join(Program(pictures[..HalfPictures], true, 0), end, Program(pictures[HalfPictures..], true, 0));
        using var container = Open(file);
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(withEnd ? HalfPictures : pictures.Count);
    }

    /// <summary>Checks that a file cut short keeps the whole packets before the cut.</summary>
    /// <param name="cut">What the file ends in.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("packet payload")]
    [Arguments("packet length")]
    [Arguments("start code")]
    [Arguments("pack header")]
    [Arguments("empty packet")]
    public async Task Read_CutShort_KeepsTheWholePackets(string cut)
    {
        var pictures = Mpeg1Pictures();
        var whole = Join(Program(pictures[..TwoPictures], true, 0));
        var last = Join(Pack(), PacketizedElementaryStream(VideoIdentifier, FirstTicks, pictures[TwoPictures]));
        var tail = cut switch
        {
            "packet payload" => last[..^1],
            "packet length" => last[..(Pack().Length + StartCodeLength + 1)],
            "start code" => last[..(Pack().Length + StartCodeLength - 1)],
            "pack header" => last[..CutPackBytes],
            _ => last[..(Pack().Length + PacketPrefix)],
        };
        using var container = Open(Join(whole, tail));
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(TwoPictures);
    }

    /// <summary>Checks that junk between packets is skipped to the next pack, including junk that looks like a start code that cannot start a packet.</summary>
    /// <param name="junk">The junk.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("no start code")]
    [Arguments("lost start code")]
    public async Task Read_JunkBetweenPackets_ResumesAtTheNextPack(string junk)
    {
        var pictures = Mpeg1Pictures();
        var between = junk == "lost start code" ? LostCode.ToArray() : Junk.ToArray();
        var file = Join(Program(pictures[..TwoPictures], true, 0), between, Program(pictures[TwoPictures..], true, 0));
        using var container = Open(file);
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(pictures.Count);
    }

    /// <summary>Checks that a file whose bytes after the junk never hold a pack ends there.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_JunkWithNoPackAfterIt_EndsTheRead()
    {
        var pictures = Mpeg1Pictures();
        var file = Join(Program(pictures[..TwoPictures], true, 0), Junk.ToArray(), Junk.ToArray(), Junk.ToArray());
        using var container = Open(file);
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(TwoPictures);
    }

    /// <summary>Checks that a program with sound and no video opens, with the sound packets timed and seekable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoVideo_OpensWithTheSound()
    {
        var frames = TrackPackets(Mp3Fixture, 1)[..KeptFrames];
        var file = Join(Pack(false, 0), Mpeg1Packet(AudioIdentifier, FirstTicks, 0, false, [.. frames.SelectMany(static frame => frame)]), End());
        using var container = Open(file);
        await Assert.That(Required.Value(container).Tracks.Count).IsEqualTo(1);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Mp3);
        var packets = ReadAll(container);
        await Assert.That(packets.Count).IsEqualTo(KeptFrames);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(packets[^1].Time + Tolerance))).IsTrue();
        await Assert.That(ReadAll(container).Count).IsEqualTo(1);
    }

    /// <summary>Checks that files with only streams this library does not read are not opened.</summary>
    /// <param name="kind">Which streams the file holds.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("AC-3")]
    [Arguments("nothing")]
    [Arguments("MPEG-4 part 2")]
    [Arguments("video that is not a video")]
    public async Task TryOpen_OnlyStreamsThatAreNotRead_IsNull(string kind)
    {
        var pictures = Mpeg1Pictures();
        var content = kind switch
        {
            "AC-3" => PacketizedElementaryStream(PrivateStream1, FirstTicks, Ac3Payload),
            "nothing" => Padding(TwoPictures),
            "MPEG-4 part 2" => Join(Map(new MpegProgramTestStream(Mpeg4VideoType, VideoIdentifier)), PacketizedElementaryStream(VideoIdentifier, FirstTicks, pictures[0])),
            _ => PacketizedElementaryStream(VideoIdentifier, FirstTicks, Junk),
        };
        await Assert.That(Open(Join(Pack(), content, End()))).IsNull();
    }

    /// <summary>Checks that packets whose headers cannot be read add nothing: a scrambled packet, one that is all header and one cut within its header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnreadablePacketHeaders_AreSkipped()
    {
        var pictures = Mpeg1Pictures();
        var scrambled = Packet(VideoIdentifier, [ScrambledFlags, 0x00, 0x00, 0x01, 0x02]);
        var headerOnly = PacketizedElementaryStream(VideoIdentifier, FirstTicks, []);
        var shortHeader = Packet(VideoIdentifier, [byte.MaxValue, byte.MaxValue]);
        var file = Join(Pack(), scrambled, headerOnly, shortHeader, Program(pictures, true, 0), End());
        using var container = Open(file);
        await AssertPicturesAsync(Required.Value(container), pictures);
    }

    /// <summary>Checks MPEG-1 packet headers: stuffing, a decoder buffer field and a missing timestamp.</summary>
    /// <param name="stuffing">The stuffing bytes at the start of each packet header.</param>
    /// <param name="bufferField">Whether the packets have a decoder buffer size field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(0, true)]
    [Arguments(LongestMpeg1Stuffing - 1, true)]
    [Arguments(LongestMpeg1Stuffing, false)]
    public async Task Read_Mpeg1PacketHeaders_GiveTheSamePictures(int stuffing, bool bufferField)
    {
        var pictures = Mpeg1Pictures();
        var parts = new List<byte[]>();
        for (var index = 0; index < pictures.Count; index++)
        {
            parts.Add(Pack(false, 0));
            parts.Add(Mpeg1Packet(VideoIdentifier, FirstTicks + (index * PictureTicks), stuffing, bufferField, pictures[index]));
        }

        using var container = Open(Join([.. parts, End()]));
        await AssertPicturesAsync(Required.Value(container), pictures);
    }

    /// <summary>Checks that an MPEG-1 packet header with more stuffing than the standard allows is skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TooMuchMpeg1Stuffing_SkipsThePacket()
    {
        var pictures = Mpeg1Pictures();
        var file = Join(Pack(false, 0), Mpeg1Packet(VideoIdentifier, FirstTicks, TooMuchStuffing, false, pictures[0]), Program(pictures, false, 0));
        using var container = Open(file);
        await AssertPicturesAsync(Required.Value(container), pictures);
    }

    /// <summary>Checks that the program stream map names the coding of a stream, wherever it comes in the file.</summary>
    /// <param name="mapType">The stream type the map gives the stream.</param>
    /// <param name="mapFirst">Whether the map comes before the packets; otherwise after.</param>
    /// <param name="codec">The coding of the track.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mpeg1VideoType, true, MediaCodec.Mpeg1Video)]
    [Arguments(Mpeg2VideoType, false, MediaCodec.Mpeg1Video)]
    public async Task Read_StreamMap_NamesTheMpegVideoCoding(int mapType, bool mapFirst, MediaCodec codec)
    {
        var pictures = Mpeg1Pictures();
        var map = Map(new MpegProgramTestStream(mapType, VideoIdentifier));
        var packets = Program(pictures, true, 0);
        using var container = Open(mapFirst ? Join(Pack(), map, packets) : Join(packets, map));
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(codec);
    }

    /// <summary>Checks that a map names H.264 video that no sequence header would, and an absent map leaves H.264 to be found from its bytes.</summary>
    /// <param name="withMap">Whether the stream has a map.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_H264Video_IsNamedWithOrWithoutAMap(bool withMap)
    {
        var units = H264Units();
        var map = withMap ? Map(new MpegProgramTestStream(H264Type, VideoIdentifier)) : [];
        using var container = Open(Join(Pack(), map, H264Program(units, 0)));
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(MediaCodec.H264);
        await Assert.That(ReadAll(container).Count).IsEqualTo(units.Count);
    }

    /// <summary>Checks that maps that are not in force, cut short or that list stream types this library does not read leave the coding to the stream's bytes or leave the stream out.</summary>
    /// <param name="kind">Which map.</param>
    /// <param name="tracks">The tracks the file has.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("next map", 1)]
    [Arguments("short map", 1)]
    [Arguments("unread type", 0)]
    public async Task Read_UnusableMaps_AreIgnoredOrSkipTheStream(string kind, int tracks)
    {
        var units = H264Units();
        var map = kind switch
        {
            "next map" => NextMapOf(new MpegProgramTestStream(Mpeg2VideoType, VideoIdentifier)),
            "short map" => Packet(MapIdentifier, [byte.MaxValue, byte.MaxValue]),
            _ => Map(new MpegProgramTestStream(Mpeg4VideoType, VideoIdentifier)),
        };
        var file = Join(Pack(), map, H264Program(units, 0));
        using var container = Open(file);
        await Assert.That(container?.Tracks.Count ?? 0).IsEqualTo(tracks);
    }

    /// <summary>Checks that two video streams and a sound stream become tracks in the order they first appear.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SeveralStreams_MakeTracksInOrderOfAppearance()
    {
        var frames = TrackPackets(Mp3Fixture, 1)[..KeptFrames];
        var pictures = Mpeg1Pictures();
        var units = H264Units();
        var file = Join(
            Pack(),
            PacketizedElementaryStream(AudioIdentifier, FirstTicks, [.. frames.SelectMany(static frame => frame)]),
            Program(pictures, true, 0),
            H264Program(units, SecondVideoIdentifier - VideoIdentifier),
            End());
        using var container = Open(file);
        await Assert.That(Required.Value(container).Tracks.Count).IsEqualTo(ThreeTracks);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Mp3);
        await Assert.That(container.Tracks[1].Codec).IsEqualTo(MediaCodec.Mpeg1Video);
        await Assert.That(container.Tracks[TwoTracks].Codec).IsEqualTo(MediaCodec.H264);
        await Assert.That(container.Tracks[TwoTracks].Index).IsEqualTo(TwoTracks);
        await Assert.That(ReadAll(container).Count).IsEqualTo(KeptFrames + pictures.Count + units.Count);
    }

    /// <summary>Checks that sound of layer 2 is an MP2 track and that a frame of another layer in a track is dropped.</summary>
    /// <param name="layerThreeFirst">Whether a layer 3 frame starts the stream, so the layer 2 frame that follows does not belong to it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Read_MpegAudioLayers_NameTheTrackFromTheFirstFrame(bool layerThreeFirst)
    {
        var layerTwo = TrackPackets(Mpeg1Fixture, 1)[0];
        var layerThree = TrackPackets(Mp3Fixture, 1)[0];
        var first = layerThreeFirst ? layerThree : layerTwo;
        var second = layerThreeFirst ? layerTwo : layerThree;
        using var container = Open(Join(Pack(), PacketizedElementaryStream(AudioIdentifier, FirstTicks, [.. first, .. second]), End()));
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(layerThreeFirst ? MediaCodec.Mp3 : MediaCodec.Mp2);
        await Assert.That(ReadAll(container).Count).IsEqualTo(1);
    }

    /// <summary>
    /// Checks that a picture whose start code is split between packets is read whole, and that the 33-bit clock wrapping between
    /// two pictures gives the gap between them, with a pack-like pattern inside a padding packet ignored.
    /// </summary>
    /// <param name="cancellationToken">Cancels encoding of the source pictures.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The constructed program cannot be opened.</exception>
    [Test]
    public async Task Read_SplitPictureAndClockWrap_PreservesBytesAndTimestampGap(CancellationToken cancellationToken)
    {
        const double SecondTime = 0.12;
        const int SplitPrefixBytes = 2;
        var picture = new VideoFrame(1, 1, 0);
        var elementary = new ArrayBufferWriter<byte>();
        MpegVideoIntraEncoder.Encode([picture, picture], new(MediaCodec.Mpeg2Video, MpegVideoFrameRate.FramesPerSecond25, 1), elementary, cancellationToken);
        var video = elementary.WrittenMemory.ToArray();
        ReadOnlySpan<byte> pictureMarker = [0, 0, 1, 0];
        var firstPicture = video.AsSpan().IndexOf(pictureMarker);
        var split = firstPicture + SplitPrefixBytes;
        var afterMarker = firstPicture + pictureMarker.Length;
        var secondPicture = afterMarker + video.AsSpan(afterMarker).IndexOf(pictureMarker);
        var firstStamp = ClockPeriod - (long)(TicksPerSecond * PictureSeconds);
        var secondStamp = firstStamp + (long)(TicksPerSecond * SecondTime);
        var file = Join(
            Pack(),
            PacketizedElementaryStream(VideoIdentifier, firstStamp, video.AsSpan(0, split)),
            Packet(PaddingIdentifier, [0x00, 0x00, 0x01, 0xBA]),
            PacketizedElementaryStream(VideoIdentifier, null, video.AsSpan(split, secondPicture - split)),
            PacketizedElementaryStream(VideoIdentifier, secondStamp, video.AsSpan(secondPicture)),
            End());
        using var container = Open(file) ?? throw new InvalidDataException("The MPEG program did not open.");
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Mpeg2Video);
        await Assert.That(container.Duration.TotalSeconds).IsEqualTo(SecondTime + PictureSeconds).Within(Tolerance);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.SequenceEqual(video.AsSpan(0, secondPicture))).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0.0).Within(Tolerance);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.SequenceEqual(video.AsSpan(secondPicture))).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(SecondTime).Within(Tolerance);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(container.Seek(TimeSpan.Zero)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
    }

    /// <summary>Checks that a read cancelled at any point of opening a file ends with a cancellation, never another failure.</summary>
    /// <param name="fixture">The fixture to open.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mpeg1Fixture)]
    [Arguments(H264Fixture)]
    public async Task Open_CancelledPartWay_StopsWithACancellation(string fixture)
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{fixture}.mpg"));
        var cancelled = 0;
        for (var reads = 0; reads < CancellationSweep; reads++)
        {
            using var source = new CancellationTokenSource();
            var stream = new CancelOnReadStream(file, source, reads);
            var window = new FileWindow(stream);
            try
            {
                using var container = new MpegTsContainer(stream, MpegProgramIndexReader.Read(window, stream, 0, source.Token));
            }
            catch (OperationCanceledException)
            {
                cancelled++;
                await stream.DisposeAsync();
            }
            finally
            {
                window.Release();
            }
        }

        await Assert.That(cancelled).IsGreaterThan(0);
    }

    /// <summary>Opens a program held in memory.</summary>
    /// <param name="file">The program.</param>
    /// <returns>The container, or <see langword="null"/> when it does not open.</returns>
    private static MediaContainer? Open(byte[] file) => MediaContainers.Open(new MemoryStream(file));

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

    /// <summary>Checks that a container reads the pictures, one packet each, evenly timed from 0.</summary>
    /// <param name="container">The container.</param>
    /// <param name="pictures">The pictures.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertPicturesAsync(MediaContainer container, List<byte[]> pictures)
    {
        var packets = ReadAll(container);
        await Assert.That(packets.Count).IsEqualTo(pictures.Count);
        for (var index = 0; index < pictures.Count; index++)
        {
            await Assert.That(packets[index].Length).IsEqualTo(pictures[index].Length);
            await Assert.That(packets[index].Time).IsEqualTo(index * PictureSeconds).Within(Tolerance);
        }
    }

    /// <summary>Makes the packs and video packets of a program, one picture in each packet.</summary>
    /// <param name="pictures">The pictures.</param>
    /// <param name="mpeg2">Whether to use MPEG-2 packs.</param>
    /// <param name="stuffing">The stuffing bytes after each MPEG-2 pack header.</param>
    /// <returns>The bytes, without an end code.</returns>
    private static byte[] Program(List<byte[]> pictures, bool mpeg2, int stuffing)
    {
        var parts = new List<byte[]>();
        for (var index = 0; index < pictures.Count; index++)
        {
            parts.Add(Pack(mpeg2, stuffing));
            parts.Add(PacketizedElementaryStream(VideoIdentifier, FirstTicks + (index * PictureTicks), pictures[index]));
        }

        return Join([.. parts]);
    }

    /// <summary>Makes the packs and video packets of an H.264 program, one access unit in each packet.</summary>
    /// <param name="units">The access units.</param>
    /// <param name="identifierOffset">The offset from the first video stream identifier.</param>
    /// <returns>The bytes.</returns>
    private static byte[] H264Program(List<byte[]> units, int identifierOffset)
    {
        var parts = new List<byte[]>();
        for (var index = 0; index < units.Count; index++)
        {
            parts.Add(Pack());
            parts.Add(PacketizedElementaryStream((byte)(VideoIdentifier + identifierOffset), FirstTicks + (index * PictureTicks), units[index]));
        }

        return Join([.. parts]);
    }

    /// <summary>Gets the first pictures of the MPEG-1 fixture.</summary>
    /// <returns>The pictures.</returns>
    private static List<byte[]> Mpeg1Pictures() => TrackPackets(Mpeg1Fixture, 0)[..KeptPictures];

    /// <summary>Gets the first access units of the H.264 fixture, the first with its parameter sets.</summary>
    /// <returns>The access units.</returns>
    private static List<byte[]> H264Units() => TrackPackets(H264Fixture, 0)[..KeptUnits];
}
