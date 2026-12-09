// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;
using HyperCodecs.Containers.MpegProgram;
using static HyperCodecs.Tests.MpegProgramTestStreams;

namespace HyperCodecs.Tests;

/// <summary>Checks the small parts of the program stream reader on their own: the map, the stream types, the pack header and the joined payload stream.</summary>
public sealed class MpegProgramPartTests
{
    /// <summary>The bytes of the stream the payload tests read from.</summary>
    private const int SourceBytes = 100;

    /// <summary>The offset in the source of the first payload.</summary>
    private const int FirstPayloadAt = 10;

    /// <summary>The length of the first payload.</summary>
    private const int FirstPayloadLength = 20;

    /// <summary>The offset in the source of the second payload.</summary>
    private const int SecondPayloadAt = 50;

    /// <summary>The length of the second payload.</summary>
    private const int SecondPayloadLength = 30;

    /// <summary>The bytes of both payloads together.</summary>
    private const int JoinedLength = FirstPayloadLength + SecondPayloadLength;

    /// <summary>A stream type.</summary>
    private const byte SomeType = 0x1B;

    /// <summary>Another stream type.</summary>
    private const byte OtherType = 0x02;

    /// <summary>The bytes of an MPEG-1 pack header.</summary>
    private const int Mpeg1Length = 12;

    /// <summary>The bytes of an MPEG-2 pack header without stuffing.</summary>
    private const int Mpeg2Length = 14;

    /// <summary>The stuffing bytes of the pack headers the tests make with stuffing.</summary>
    private const int Stuffing = 3;

    /// <summary>The offset in a pack header of a byte that holds markers.</summary>
    private const int MarkerAt = 6;

    /// <summary>The offset in a pack header of the byte after the start code, which tells MPEG-1 from MPEG-2.</summary>
    private const int VersionAt = 4;

    /// <summary>A position in the joined stream, in the first payload.</summary>
    private const int EarlyPosition = 2;

    /// <summary>A step back of two bytes.</summary>
    private const int TwoBack = -2;

    /// <summary>A stream identifier of the map tests.</summary>
    private const int SomeStreamIdentifier = 0xE0;

    /// <summary>The bytes of the length-prefixed descriptor the map tests add.</summary>
    private const int DescriptorLength = 3;

    /// <summary>Gets a map's first four bytes: it is in force, and the program has no descriptors.</summary>
    private static ReadOnlySpan<byte> MapStart => [0xE1, 0xFF, 0x00, 0x00];

    /// <summary>Checks which maps give which stream types.</summary>
    /// <param name="kind">The map.</param>
    /// <param name="listed">Whether the stream listed gets its type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("one entry", true)]
    [Arguments("program descriptors", true)]
    [Arguments("entry descriptors", true)]
    [Arguments("not in force", false)]
    [Arguments("too short", false)]
    [Arguments("descriptors past the end", false)]
    [Arguments("entries cut short", false)]
    [Arguments("entries length too long", true)]
    public async Task ReadTypes_Map_GivesTheListedTypes(string kind, bool listed)
    {
        byte[] entry = [SomeType, SomeStreamIdentifier, 0x00, 0x00];
        byte[] entryWithDescriptor = [SomeType, SomeStreamIdentifier, 0x00, DescriptorLength, 0x01, 0x02, 0x03];
        var map = kind switch
        {
            "one entry" => [.. MapStart, 0x00, (byte)entry.Length, .. entry],
            "program descriptors" => [MapStart[0], MapStart[1], 0x00, 0x02, 0xAA, 0xBB, 0x00, (byte)entry.Length, .. entry],
            "entry descriptors" => [.. MapStart, 0x00, (byte)entryWithDescriptor.Length, .. entryWithDescriptor],
            "not in force" => [0x61, MapStart[1], 0x00, 0x00, 0x00, (byte)entry.Length, .. entry],
            "too short" => MapStart.ToArray(),
            "descriptors past the end" => [MapStart[0], MapStart[1], 0x00, 0x7F, 0x00, 0x00],
            "entries cut short" => [.. MapStart, 0x00, (byte)entry.Length, SomeType, SomeStreamIdentifier],
            _ => [.. MapStart, 0xFF, 0xFF, .. entry],
        };
        var types = new byte[MpegProgramMap.StreamIdentifierCount];
        MpegProgramMap.ReadTypes(map, types);
        await Assert.That(types[SomeStreamIdentifier]).IsEqualTo(listed ? SomeType : (byte)0);
    }

    /// <summary>Checks that a map with several entries gives every type, skipping the descriptors between them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadTypes_SeveralEntries_GivesEveryType()
    {
        byte[] entries = [SomeType, SomeStreamIdentifier, 0x00, DescriptorLength, 0x01, 0x02, 0x03, OtherType, SomeStreamIdentifier + 1, 0x00, 0x00];
        byte[] map = [.. MapStart, 0x00, (byte)entries.Length, .. entries];
        var types = new byte[MpegProgramMap.StreamIdentifierCount];
        MpegProgramMap.ReadTypes(map, types);
        await Assert.That(types[SomeStreamIdentifier]).IsEqualTo(SomeType);
        await Assert.That(types[SomeStreamIdentifier + 1]).IsEqualTo(OtherType);
    }

    /// <summary>Checks the codings of the stream types.</summary>
    /// <param name="streamType">The stream type.</param>
    /// <param name="codec">The coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mpeg1VideoType, MediaCodec.Mpeg1Video)]
    [Arguments(Mpeg2VideoType, MediaCodec.Mpeg2Video)]
    [Arguments(Mpeg1AudioType, MediaCodec.Mp3)]
    [Arguments(H264Type, MediaCodec.H264)]
    [Arguments(Mpeg4VideoType, MediaCodec.Mpeg4Visual)]
    [Arguments(MpegProgramStreamTypes.Unspecified, MediaCodec.Unknown)]
    [Arguments(MpegProgramStreamTypes.DvdLinearPcm, MediaCodec.Pcm)]
    public async Task CodecOf_StreamType_NamesTheCoding(int streamType, MediaCodec codec) =>
        await Assert.That(MpegProgramStreamTypes.CodecOf(streamType)).IsEqualTo(codec);

    /// <summary>Checks which sub-streams of private stream 1 are linear PCM.</summary>
    /// <param name="subStream">The sub-stream identifier.</param>
    /// <param name="linearPcm">Whether it is linear PCM.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x9F, false)]
    [Arguments(0xA0, true)]
    [Arguments(0xA7, true)]
    [Arguments(0xA8, false)]
    public async Task IsLinearPcm_SubStream_IsTrueForTheEightPcmStreams(int subStream, bool linearPcm) =>
        await Assert.That(MpegProgramStreamTypes.IsLinearPcm((byte)subStream)).IsEqualTo(linearPcm);

    /// <summary>Checks which stream identifiers are audio and which are video.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="audio">Whether it is an audio stream.</param>
    /// <param name="video">Whether it is a video stream.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0xBF, false, false)]
    [Arguments(0xC0, true, false)]
    [Arguments(0xDF, true, false)]
    [Arguments(0xE0, false, true)]
    [Arguments(0xEF, false, true)]
    [Arguments(0xF0, false, false)]
    public async Task StreamIdentifiers_Identifier_IsAudioOrVideoWithinItsRange(int identifier, bool audio, bool video)
    {
        await Assert.That(MpegProgramStreamIdentifiers.IsAudio((byte)identifier)).IsEqualTo(audio);
        await Assert.That(MpegProgramStreamIdentifiers.IsVideo((byte)identifier)).IsEqualTo(video);
    }

    /// <summary>Checks the pack header reader on valid headers and every way a header can be invalid.</summary>
    /// <param name="kind">The header.</param>
    /// <param name="length">The length expected, or 0 for an invalid header.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("MPEG-1", 12)]
    [Arguments("MPEG-2", 14)]
    [Arguments("MPEG-2 with stuffing", 17)]
    [Arguments("too short for MPEG-1", 0)]
    [Arguments("MPEG-1 bad marker", 0)]
    [Arguments("MPEG-2 too short", 0)]
    [Arguments("MPEG-2 stuffing cut short", 0)]
    [Arguments("MPEG-2 bad marker", 0)]
    [Arguments("MPEG-2 bad stuffing", 0)]
    [Arguments("unknown version", 0)]
    public async Task ReadLength_Header_GivesTheLengthOrZero(string kind, int length)
    {
        var header = kind switch
        {
            "MPEG-1" or "too short for MPEG-1" or "MPEG-1 bad marker" => Pack(false, 0),
            "MPEG-2 with stuffing" or "MPEG-2 stuffing cut short" or "MPEG-2 bad stuffing" => Pack(true, Stuffing),
            _ => Pack(true, 0),
        };
        header = kind switch
        {
            "too short for MPEG-1" => header.AsSpan(0, Mpeg1Length - 1).ToArray(),
            "MPEG-1 bad marker" or "MPEG-2 bad marker" => With(header, MarkerAt, 0),
            "MPEG-2 too short" => header.AsSpan(0, Mpeg2Length - 1).ToArray(),
            "MPEG-2 stuffing cut short" => header.AsSpan(0, Mpeg2Length + 1).ToArray(),
            "MPEG-2 bad stuffing" => With(header, Mpeg2Length, 0),
            "unknown version" => With(header, VersionAt, 0x80),
            _ => header,
        };
        await Assert.That(MpegProgramPackHeader.ReadLength(header)).IsEqualTo(length);
    }

    /// <summary>Checks the joined stream: its length, flags, reads across payloads, seeks and refusals.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VideoStream_Payloads_ReadAsOneSeekableStream()
    {
        var (source, segments) = Payloads();
        await using var stream = new MpegProgramVideoStream(source, segments);
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanSeek).IsTrue();
        await Assert.That(stream.CanWrite).IsFalse();
        await Assert.That(stream.Length).IsEqualTo(JoinedLength);
        var whole = new byte[JoinedLength];
        await Assert.That(stream.Read(whole, 0, whole.Length)).IsEqualTo(JoinedLength);
        await Assert.That(whole.AsSpan(0, FirstPayloadLength).SequenceEqual(source.ToArray().AsSpan(FirstPayloadAt, FirstPayloadLength))).IsTrue();
        await Assert.That(whole.AsSpan(FirstPayloadLength).SequenceEqual(source.ToArray().AsSpan(SecondPayloadAt, SecondPayloadLength))).IsTrue();
        await Assert.That(stream.Read(whole, 0, whole.Length)).IsEqualTo(0);
        await Assert.That(stream.Position).IsEqualTo(JoinedLength);
        stream.Flush();
        segments.Return();
    }

    /// <summary>Checks seeking from each origin, then reading from the middle of a payload and back into the first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VideoStream_Seek_ReadsFromThePositionFound()
    {
        var (source, segments) = Payloads();
        await using var stream = new MpegProgramVideoStream(source, segments);
        var bytes = source.ToArray();
        var one = new byte[1];
        await Assert.That(stream.Seek(FirstPayloadLength + 1, SeekOrigin.Begin)).IsEqualTo(FirstPayloadLength + 1);
        await Assert.That(stream.Read(one)).IsEqualTo(1);
        await Assert.That(one[0]).IsEqualTo(bytes[SecondPayloadAt + 1]);
        await Assert.That(stream.Seek(TwoBack, SeekOrigin.Current)).IsEqualTo(FirstPayloadLength);
        await Assert.That(stream.Read(one)).IsEqualTo(1);
        await Assert.That(one[0]).IsEqualTo(bytes[SecondPayloadAt]);
        await Assert.That(stream.Seek(-1, SeekOrigin.End)).IsEqualTo(JoinedLength - 1);
        await Assert.That(stream.Read(one)).IsEqualTo(1);
        await Assert.That(one[0]).IsEqualTo(bytes[SecondPayloadAt + SecondPayloadLength - 1]);
        stream.Position = EarlyPosition;
        await Assert.That(stream.Read(one)).IsEqualTo(1);
        await Assert.That(one[0]).IsEqualTo(bytes[FirstPayloadAt + EarlyPosition]);
        await Assert.That(stream.Read(Span<byte>.Empty)).IsEqualTo(0);
        segments.Return();
    }

    /// <summary>Checks that a stream refuses a negative position, an unknown origin, writes and a change of length.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VideoStream_Misuse_Throws()
    {
        var (source, segments) = Payloads();
        await using var stream = new MpegProgramVideoStream(source, segments);
        await Assert.That(() => stream.Seek(-1, SeekOrigin.Begin)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => stream.Seek(0, (SeekOrigin)SourceBytes)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => stream.Write([1], 0, 1)).Throws<NotSupportedException>();
        await Assert.That(() => stream.SetLength(1)).Throws<NotSupportedException>();
        segments.Return();
    }

    /// <summary>Checks that a stream with no payloads is empty, and that a read stops where the file ends before a payload does.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VideoStream_EmptyOrCutFile_ReadsLess()
    {
        var empty = new ContainerPooledList<MpegProgramVideoSegment>();
        await using var nothing = new MemoryStream();
        await using var none = new MpegProgramVideoStream(nothing, empty);
        await Assert.That(none.Length).IsEqualTo(0);
        await Assert.That(none.Read(new byte[1], 0, 1)).IsEqualTo(0);
        empty.Return();

        var (source, segments) = Payloads();
        source.SetLength(SecondPayloadAt + 1);
        await using var cut = new MpegProgramVideoStream(source, segments);
        var buffer = new byte[JoinedLength];
        await Assert.That(cut.Read(buffer, 0, buffer.Length)).IsEqualTo(FirstPayloadLength + 1);
        segments.Return();
    }

    /// <summary>Copies a header with one byte changed.</summary>
    /// <param name="header">The header.</param>
    /// <param name="index">The byte to change.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The changed copy.</returns>
    private static byte[] With(byte[] header, int index, byte value)
    {
        var copy = header.ToArray();
        copy[index] = value;
        return copy;
    }

    /// <summary>Makes a source stream and the two payloads in it that make up the joined stream.</summary>
    /// <returns>The source and the payloads.</returns>
    private static MpegProgramTestPayloads Payloads()
    {
        var bytes = new byte[SourceBytes];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)(index + 1);
        }

        var segments = new ContainerPooledList<MpegProgramVideoSegment>();
        segments.Add(new(FirstPayloadAt, 0, FirstPayloadLength, null));
        segments.Add(new(SecondPayloadAt, FirstPayloadLength, SecondPayloadLength, null));
        return new(new(bytes), segments);
    }
}
