// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Containers;
using HyperCodecs.Containers.Avi;

namespace HyperCodecs.Tests;

/// <summary>Checks how the AVI reader walks headers, data lists, indexes and OpenDML segments, including damaged ones.</summary>
public sealed class AviIndexReaderTests
{
    /// <summary>The bytes of each test video chunk.</summary>
    private const int PictureChunk = 4;

    /// <summary>The AVIIF_KEYFRAME flag.</summary>
    private const uint KeyFlag = 0x10;

    /// <summary>The AVIIF_LIST flag of an index entry for a "rec " list.</summary>
    private const uint ListFlag = 0x01;

    /// <summary>The top bit of a standard index entry's size, set for a chunk that is not a key frame.</summary>
    private const uint NotKey = 0x8000_0000;

    /// <summary>The offset of the RIFF length in a file.</summary>
    private const int RiffLengthAt = 4;

    /// <summary>The samples a second of test sound.</summary>
    private const uint SoundRate = 8_000;

    /// <summary>The bytes of a 16-bit mono sample.</summary>
    private const ushort SoundBlock = 2;

    /// <summary>The bits of a 16-bit sample.</summary>
    private const ushort SoundBits = 16;

    /// <summary>The bytes of each test sound chunk.</summary>
    private const int SoundChunk = 800;

    /// <summary>The seconds of one test picture.</summary>
    private const double PictureTime = 0.1;

    /// <summary>The third picture of a test stream, numbered from zero, and the value its data is filled with.</summary>
    private const byte ThirdPicture = 2;

    /// <summary>The fourth picture of a test stream, numbered from zero, and the value its data is filled with.</summary>
    private const byte FourthPicture = 3;

    /// <summary>Two pictures.</summary>
    private const int TwoPictures = 2;

    /// <summary>The extra format bytes of the odd format test.</summary>
    private const int ExtraLength = 2;

    /// <summary>The largest difference allowed between times computed two ways.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>Entries enough to need more than one batch of index reading.</summary>
    private const int ManyEntries = 4_100;

    /// <summary>The fills of the first two test pictures.</summary>
    private static readonly byte[] FirstTwoFills = [0, 1];

    /// <summary>Gets the names of the files that do not open.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> UnopenableFiles() =>
    [
        "short", "wave", "no header list", "text stream", "no rate", "no scale", "no format", "no stream header", "short stream header",
        "short video format", "short sound format", "list type cut off",
    ];

    /// <summary>
    /// Checks the original index: its key flags reach the right packets, empty chunks keep their place, and entries for lists,
    /// palettes, unknown streams and chunks past the data are passed over.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LegacyIndex_MarksOnlyItsKeyFrames()
    {
        var movie = AviTestFiles.Movie(
            AviTestFiles.Data("00dc", PictureChunk, 0),
            AviTestChunks.Chunk("00dc", []),
            AviTestChunks.List("rec ", AviTestFiles.Data("00dc", PictureChunk, ThirdPicture), AviTestFiles.Data("00dc", PictureChunk, FourthPicture)),
            AviTestFiles.Data("JUNK", PictureChunk, 0),
            AviTestFiles.Data("00pc", PictureChunk, 0),
            AviTestFiles.Data("07dc", PictureChunk, 0),
            AviTestFiles.Data("a0dc", PictureChunk, 0),
            AviTestFiles.Data("0adc", PictureChunk, 0));
        var index = AviTestChunks.LegacyIndex(
            new("00dc", KeyFlag, PictureChunk),
            new("00dc", KeyFlag, 0),
            new("rec ", ListFlag, 0),
            new("00dc", 0, PictureChunk),
            new("00pc", KeyFlag, PictureChunk),
            new("00dc", KeyFlag, PictureChunk),
            new("07dc", KeyFlag, PictureChunk),
            new("00dc", KeyFlag, PictureChunk));
        using var container = AviTestFiles.Open(AviTestFiles.File([AviTestFiles.VideoList("VP60")], movie, index));
        var packets = AviTestFiles.ReadAll(Required.Value(container));
        await Assert.That(packets).IsEquivalentTo([
            new AviTestPacket(0, 0, PictureTime, PictureChunk, true, 0),
            new AviTestPacket(0, ThirdPicture / (double)AviTestFiles.FramesPerSecond, PictureTime, PictureChunk, false, ThirdPicture),
            new AviTestPacket(0, FourthPicture / (double)AviTestFiles.FramesPerSecond, PictureTime, PictureChunk, true, FourthPicture)]);
        await Assert.That(Required.Value(container).Duration.TotalSeconds).IsEqualTo(PictureTime * (FourthPicture + 1)).Within(Tolerance);
    }

    /// <summary>Checks that without an index every chunk is a key frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoIndex_MakesEveryChunkAKey()
    {
        var movie = AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0), AviTestFiles.Data("00db", PictureChunk, 1));
        using var container = AviTestFiles.Open(AviTestFiles.File([AviTestFiles.VideoList("VP60")], movie));
        var packets = AviTestFiles.ReadAll(Required.Value(container));
        await Assert.That(packets.Count).IsEqualTo(TwoPictures);
        await Assert.That(packets.TrueForAll(static packet => packet.IsKey)).IsTrue();
    }

    /// <summary>
    /// Checks OpenDML files: standard indexes in both segments win over the original index, sound stays a key frame, and standard
    /// indexes of another type, with short entries, for an unknown stream or too short for their header are passed over.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_StandardIndexesAcrossSegments_WinOverTheOriginalIndex()
    {
        var sound = new AviTestSound(1, 1, SoundRate, SoundBlock, SoundBits);
        var first = AviTestFiles.File(
            [AviTestFiles.VideoList("VP60"), AviTestFiles.SoundList(sound, SoundBlock)],
            AviTestFiles.Movie(
                AviTestFiles.Data("00dc", PictureChunk, 0),
                AviTestFiles.Data("01wb", SoundChunk, 0),
                AviTestFiles.Data("00dc", PictureChunk, 1),
                AviTestChunks.StandardIndex(AviTestChunks.StandardFields("00", "dc", TwoPictures), PictureChunk, PictureChunk | NotKey),
                AviTestChunks.StandardIndex(AviTestChunks.StandardFields("01", "wb", 1), SoundChunk | NotKey),
                AviTestChunks.StandardIndex(AviTestChunks.StandardFields("00", "dc", 1) with { IndexType = 0 }, PictureChunk),
                AviTestChunks.StandardIndex(AviTestChunks.StandardFields("00", "dc", 1) with { EntryWords = 1 }, PictureChunk),
                AviTestChunks.StandardIndex(AviTestChunks.StandardFields("00", "zz", 1), PictureChunk),
                AviTestChunks.Chunk("ix00", new byte[PictureChunk])),
            AviTestChunks.LegacyIndex(new("00dc", 0, PictureChunk), new("00dc", KeyFlag, PictureChunk)));
        var second = AviTestChunks.Riff(
            "AVIX",
            AviTestFiles.Movie(
                AviTestFiles.Data("00dc", PictureChunk, ThirdPicture),
                AviTestFiles.Data("00dc", PictureChunk, FourthPicture),
                AviTestChunks.StandardIndex(AviTestChunks.StandardFields("00", "dc", TwoPictures), PictureChunk | NotKey, PictureChunk)));
        using var container = AviTestFiles.Open(AviTestChunks.Join(first, second));
        var packets = AviTestFiles.ReadAll(Required.Value(container));
        var video = packets.Where(static packet => packet.Track == 0).Select(static packet => packet.IsKey).ToArray();
        await Assert.That(video).IsEquivalentTo([true, false, false, true]);
        await Assert.That(packets.Single(static packet => packet.Track == 1).IsKey).IsTrue();
    }

    /// <summary>Checks indexes long enough to be read in several batches, both kinds.</summary>
    /// <param name="standard">Whether the index is an OpenDML standard index rather than an original index.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_LongIndex_MarksEveryEntry(bool standard)
    {
        var chunks = new List<byte[]>();
        var sizes = new uint[ManyEntries];
        var entries = new AviTestIndexEntry[ManyEntries];
        for (var entry = 0; entry < ManyEntries; entry++)
        {
            chunks.Add(AviTestFiles.Data("00dc", 1, 1));
            var isKey = entry == ManyEntries - 1;
            sizes[entry] = isKey ? 1 : 1 | NotKey;
            entries[entry] = new("00dc", isKey ? KeyFlag : 0, 1);
        }

        var index = standard ? AviTestChunks.StandardIndex(AviTestChunks.StandardFields("00", "dc", ManyEntries), sizes) : AviTestChunks.LegacyIndex(entries);
        using var container = AviTestFiles.Open(AviTestFiles.File([AviTestFiles.VideoList("VP60")], AviTestFiles.Movie([.. chunks, standard ? index : []]), standard ? [] : index));
        var packets = AviTestFiles.ReadAll(Required.Value(container));
        await Assert.That(packets.Count).IsEqualTo(ManyEntries);
        await Assert.That(packets.Count(static packet => packet.IsKey)).IsEqualTo(1);
        await Assert.That(packets[^1].IsKey).IsTrue();
    }

    /// <summary>Checks that an original index cut off by the end of the file gives what it holds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LegacyIndexCutOff_UsesTheEntriesPresent()
    {
        const uint ClaimedLength = 4_096;
        var index = AviTestChunks.LegacyIndex(new("00dc", 0, PictureChunk), new("00dc", KeyFlag, PictureChunk));
        BinaryPrimitives.WriteUInt32LittleEndian(index.AsSpan(sizeof(uint)), ClaimedLength);
        var movie = AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0), AviTestFiles.Data("00dc", PictureChunk, 1));
        using var container = AviTestFiles.Open(AviTestFiles.File([AviTestFiles.VideoList("VP60")], movie, index));
        var packets = AviTestFiles.ReadAll(Required.Value(container));
        await Assert.That(packets.Select(static packet => packet.IsKey).ToArray()).IsEquivalentTo([false, true]);
    }

    /// <summary>Checks that a chunk running past the end of its list, or too long to be a packet, ends the data, and that a list too short for its type is stepped over.</summary>
    /// <param name="claimedLength">The length the last chunk claims.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1_000U)]
    [Arguments(0x8000_0000U)]
    public async Task Read_ChunkPastTheEnd_EndsTheData(uint claimedLength)
    {
        var movie = AviTestFiles.Movie(
            AviTestFiles.Data("00dc", PictureChunk, 0),
            AviTestChunks.Chunk("LIST", [0, 0]),
            AviTestFiles.Data("00dc", PictureChunk, 1),
            AviTestChunks.Chunk("00dc", claimedLength, new byte[PictureChunk]));
        using var container = AviTestFiles.Open(AviTestFiles.File([AviTestFiles.VideoList("VP60")], movie));
        var packets = AviTestFiles.ReadAll(Required.Value(container));
        await Assert.That(packets.Select(static packet => packet.First).ToArray()).IsEquivalentTo(FirstTwoFills);
    }

    /// <summary>Checks that a segment length of zero, or one past the end of the file, reads to the end of the file.</summary>
    /// <param name="length">The length the RIFF header claims.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(uint.MaxValue)]
    public async Task Read_SegmentLengthUnknownOrTooLong_ReadsToTheEnd(uint length)
    {
        var file = AviTestFiles.File([AviTestFiles.VideoList("VP60")], AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0)));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(RiffLengthAt), length);
        using var container = AviTestFiles.Open(AviTestChunks.Join(file, AviTestChunks.Chunk("LIST", uint.MaxValue, [])));
        await Assert.That(AviTestFiles.ReadAll(Required.Value(container)).Count).IsEqualTo(1);
    }

    /// <summary>Checks that a RIFF chunk after the file that is not an OpenDML segment is not read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_RiffOfAnotherForm_IsNotASegment()
    {
        var file = AviTestFiles.File([AviTestFiles.VideoList("VP60")], AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0)));
        var other = AviTestChunks.Riff("WAVE", AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 1)));
        using var container = AviTestFiles.Open(AviTestChunks.Join(file, other));
        await Assert.That(AviTestFiles.ReadAll(Required.Value(container)).Count).IsEqualTo(1);
    }

    /// <summary>Checks the files that are not AVI or have no stream to expose.</summary>
    /// <param name="name">The case.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(UnopenableFiles))]
    public async Task TryOpen_NotAviOrNoStream_IsNull(string name)
    {
        await using var stream = new MemoryStream(UnopenableFile(name));
        await Assert.That(AviContainer.TryOpen(stream)).IsNull();
        await Assert.That(stream.Position).IsEqualTo(0);
    }

    /// <summary>Checks that streams that are not exposed keep their stream numbers, so the chunks of later streams reach the right track.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_StreamAfterAnUnexposedOne_KeepsItsNumber()
    {
        var text = AviTestChunks.List("strl", AviTestChunks.StreamHeader("txts", "\0\0\0\0", new(1, 1, 0, 0)), AviTestChunks.BitmapFormat("TEXT", 1, 1, []));
        var movie = AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0), AviTestFiles.Data("01dc", PictureChunk, 1));
        using var container = AviTestFiles.Open(AviTestFiles.File([text, AviTestFiles.VideoList("VP60")], movie));
        var packets = AviTestFiles.ReadAll(Required.Value(container));
        await Assert.That(Required.Value(container).Tracks.Count).IsEqualTo(1);
        await Assert.That(packets.Single().First).IsEqualTo((byte)1);
    }

    /// <summary>
    /// Checks that H.264 stored as a byte stream takes its parameter sets from its own first packet, past another stream's packet,
    /// and that an H.264 stream with no packets keeps an empty configuration.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ByteStreamH264_TakesTheSetsOfItsFirstPacket()
    {
        byte[] accessUnit = [0, 0, 0, 1, 0x67, 0x42, 0x0A, 0, 0, 0, 1, 0x68, 0xCE, 0, 0, 1, 0x65, 0x88];
        byte[] expected = [0, 0, 0, 1, 0x67, 0x42, 0x0A, 0, 0, 0, 1, 0x68, 0xCE];
        var movie = AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0), AviTestChunks.Chunk("01dc", accessUnit));
        using var container = AviTestFiles.Open(AviTestFiles.File([AviTestFiles.VideoList("VP60"), AviTestFiles.VideoList("H264"), AviTestFiles.VideoList("X264")], movie));
        await Assert.That(Required.Value(container).Tracks[1].Configuration.ToArray()).IsEquivalentTo(expected);
        await Assert.That(container.Tracks[2].Configuration.Length).IsEqualTo(0);
    }

    /// <summary>Checks which codecs keep the bytes after the bitmap header as their configuration: VP6 and Motion JPEG never do.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="keepsExtra">Whether the track keeps the extra bytes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("VP62", false)]
    [Arguments("VP6F", false)]
    [Arguments("VP6A", false)]
    [Arguments("MJPG", false)]
    [Arguments("FLV1", true)]
    public async Task Open_ExtraFormatBytes_KeptOnlyByCodecsThatUseThem(string compression, bool keepsExtra)
    {
        byte[] extra = [1, 2, 3];
        var video = AviTestChunks.List("strl", AviTestChunks.StreamHeader("vids", compression, new(1, AviTestFiles.FramesPerSecond, 0, 0)), AviTestChunks.BitmapFormat(compression, 1, 1, extra));
        using var container = AviTestFiles.Open(AviTestFiles.File([video], AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0))));
        await Assert.That(Required.Value(container).Tracks[0].Configuration.Length).IsEqualTo(keepsExtra ? extra.Length : 0);
    }

    /// <summary>Checks that only the first hundred streams, all that two digits can number, are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MoreThanAHundredStreams_KeepsTheFirstHundred()
    {
        const int Streams = AviHeaderReader.MostStreams + 1;
        var sound = AviTestFiles.SoundList(new(1, 1, SoundRate, SoundBlock, SoundBits), SoundBlock);
        using var container = AviTestFiles.Open(AviTestFiles.File([.. Enumerable.Repeat(sound, Streams)]));
        await Assert.That(Required.Value(container).Tracks.Count).IsEqualTo(AviHeaderReader.MostStreams);
    }

    /// <summary>
    /// Checks sound timing: uncompressed sound with no sample size counts whole blocks, a start offset delays the stream, and
    /// compressed sound with no sample size counts one unit a chunk.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SoundClocks_TimeByBlocksOrChunks()
    {
        const ushort Mp3 = 0x0055;
        const uint Mp3Frame = 1_152;
        const double ChunkSeconds = 0.05;
        const double Mp3Seconds = 0.144;
        var pcm = AviTestChunks.List(
            "strl",
            AviTestChunks.StreamHeader("auds", "\0\0\0\0", new(1, SoundRate, SoundRate, 0)),
            AviTestChunks.WaveFormat(new(1, 1, SoundRate, SoundBlock, SoundBits), []));
        var mp3 = AviTestChunks.List(
            "strl",
            AviTestChunks.StreamHeader("auds", "\0\0\0\0", new(Mp3Frame, SoundRate, 0, 0)),
            AviTestChunks.WaveFormat(new(Mp3, 1, SoundRate, 1, 0), []));
        var movie = AviTestFiles.Movie(
            AviTestFiles.Data("00wb", SoundChunk, 0),
            AviTestFiles.Data("00wb", SoundChunk, 1),
            AviTestFiles.Data("01wb", PictureChunk, 0),
            AviTestFiles.Data("01wb", PictureChunk, 1));
        using var container = AviTestFiles.Open(AviTestFiles.File([pcm, mp3], movie));
        var packets = AviTestFiles.ReadAll(Required.Value(container));
        await Assert.That(packets[1].Time).IsEqualTo(1 + ChunkSeconds).Within(Tolerance);
        await Assert.That(packets[1].Duration).IsEqualTo(ChunkSeconds).Within(Tolerance);
        await Assert.That(packets[^1].Time).IsEqualTo(Mp3Seconds).Within(Tolerance);
        await Assert.That(packets[^1].Duration).IsEqualTo(Mp3Seconds).Within(Tolerance);
    }

    /// <summary>Checks formats with odd fields: negative widths, the most negative height, no extra bytes, and AAC extra lengths past the format.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_OddFormatFields_AreKeptInRange()
    {
        const int HeaderLengthAt = 8;
        const int ExtraLengthAt = 24;
        var wide = AviTestChunks.BitmapFormat("FFV1", -1, int.MinValue, new byte[ExtraLength]);
        var bare = AviTestChunks.BitmapFormat("FFV1", 1, 1, []);
        var aac = AviTestChunks.WaveFormat(new(0x00FF, 1, SoundRate, 0, 0), new byte[ExtraLength]);
        BinaryPrimitives.WriteUInt16LittleEndian(aac.AsSpan(ExtraLengthAt), ushort.MaxValue);
        var shortAac = AviTestChunks.Chunk("strf", AviTestChunks.WaveFormat(new(0x00FF, 1, SoundRate, 0, 0), []).AsSpan(HeaderLengthAt, WaveFileHeader.PcmSize));
        var header = AviTestChunks.StreamHeader("vids", "FFV1", new(1, 1, 0, uint.MaxValue));
        var soundHeader = AviTestChunks.StreamHeader("auds", "\0\0\0\0", new(1, 1, 0, 0));
        using var container = AviTestFiles.Open(AviTestFiles.File([
            AviTestChunks.List("strl", header, wide),
            AviTestChunks.List("strl", header, bare),
            AviTestChunks.List("strl", soundHeader, aac),
            AviTestChunks.List("strl", soundHeader, shortAac)]));
        await Assert.That(Required.Value(container).Tracks[0].Width).IsEqualTo(0);
        await Assert.That(container.Tracks[0].Height).IsEqualTo(int.MaxValue);
        await Assert.That(container.Tracks[0].Configuration.Length).IsEqualTo(ExtraLength);
        await Assert.That(container.Tracks[1].Configuration.Length).IsEqualTo(0);
        await Assert.That(container.Tracks[2].Configuration.Length).IsEqualTo(sizeof(int) + ExtraLength);
        await Assert.That(container.Tracks[3].Configuration.Length).IsEqualTo(0);
    }

    /// <summary>Checks that the scan stops when cancelled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Cancelled_Throws()
    {
        await using var stream = new MemoryStream(AviTestFiles.File([AviTestFiles.VideoList("VP60")], AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0))));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var window = new FileWindow(stream);
        await Assert.That(() => AviIndexReader.Read(window, 0, cancellation.Token)).Throws<OperationCanceledException>();
        window.Release();
    }

    /// <summary>Builds a file that does not open.</summary>
    /// <param name="name">The case.</param>
    /// <returns>The file.</returns>
    private static byte[] UnopenableFile(string name)
    {
        const int ShortLength = 40;
        var videoFormat = AviTestChunks.BitmapFormat("VP60", 1, 1, []);
        var clock = new AviTestClock(1, 1, 0, 0);
        return name switch
        {
            "short" => [0x52, 0x49, 0x46],
            "wave" => AviTestChunks.Riff("WAVE", AviTestChunks.Chunk("fmt ", new byte[WaveFileHeader.PcmSize])),
            "no header list" => AviTestChunks.Riff("AVI ", AviTestFiles.Movie(AviTestFiles.Data("00dc", PictureChunk, 0))),
            "text stream" => AviTestFiles.File([AviTestChunks.List("strl", AviTestChunks.StreamHeader("txts", "\0\0\0\0", clock), videoFormat)]),
            "no rate" => AviTestFiles.File([AviTestChunks.List("strl", AviTestChunks.StreamHeader("vids", "VP60", clock with { Rate = 0 }), videoFormat)]),
            "no scale" => AviTestFiles.File([AviTestChunks.List("strl", AviTestChunks.StreamHeader("vids", "VP60", clock with { Scale = 0 }), videoFormat)]),
            "no format" => AviTestFiles.File([AviTestChunks.List("strl", AviTestChunks.StreamHeader("vids", "VP60", clock))]),
            "no stream header" => AviTestFiles.File([AviTestChunks.List("strl", videoFormat)]),
            "short stream header" => AviTestFiles.File([AviTestChunks.List("strl", AviTestChunks.Chunk("strh", new byte[ShortLength]), videoFormat)]),
            "short video format" => AviTestFiles.File([AviTestChunks.List("strl", AviTestChunks.StreamHeader("vids", "VP60", clock), AviTestChunks.Chunk("strf", new byte[ShortLength - 1]))]),
            "short sound format" => AviTestFiles.File([
                AviTestChunks.List("strl", AviTestChunks.StreamHeader("auds", "\0\0\0\0", clock), AviTestChunks.Chunk("strf", new byte[WaveFileHeader.PcmSize - 1]))]),
            _ => AviTestChunks.Join(AviTestChunks.Riff("AVI ", AviTestChunks.Chunk("JUNK", [])), AviTestChunks.Chunk("LIST", PictureChunk, [])),
        };
    }
}
