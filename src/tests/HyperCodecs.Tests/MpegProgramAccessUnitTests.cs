// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;
using HyperCodecs.Containers.MpegProgram;
using HyperCodecs.Containers.MpegTs;
using static HyperCodecs.Tests.MpegProgramTestStreams;

namespace HyperCodecs.Tests;

/// <summary>Checks how H.264 access units are found in a program stream's packets, and how the ones no packet times are timed.</summary>
public sealed class MpegProgramAccessUnitTests
{
    /// <summary>The bytes of the delimiter and slice that make one test access unit.</summary>
    private const int UnitLength = 13;

    /// <summary>The bytes of two test access units.</summary>
    private const int TwoUnitsLength = UnitLength * 2;

    /// <summary>Two access units.</summary>
    private const int TwoUnits = 2;

    /// <summary>The 90 kHz ticks between two pictures at 25 a second.</summary>
    private const long PictureTicks = 3_600;

    /// <summary>The ticks of two pictures.</summary>
    private const long TwoPictureTicks = PictureTicks * 2;

    /// <summary>The ticks of three pictures.</summary>
    private const long ThreePictureTicks = PictureTicks * 3;

    /// <summary>The ticks of four pictures.</summary>
    private const long FourPictureTicks = PictureTicks * 4;

    /// <summary>The ticks of five pictures.</summary>
    private const long FivePictureTicks = PictureTicks * 5;

    /// <summary>The period of the 33-bit clock.</summary>
    private const long ClockPeriod = 1L << 33;

    /// <summary>A start time.</summary>
    private const long StartTicks = 10_000;

    /// <summary>A start time less than a picture after the clock's start.</summary>
    private const long EarlyTicks = 1_000;

    /// <summary>The access units of the long stream.</summary>
    private const int LongUnits = 3_000;

    /// <summary>The bytes of an access unit of the long stream.</summary>
    private const int LongUnitLength = 66;

    /// <summary>The bytes of a packetized elementary stream payload of the long stream.</summary>
    private const int LongPieceLength = 2_048;

    /// <summary>The bytes asked of the file window for each chunk, which the scan tests make chunks of at least.</summary>
    private const int Chunk = MpegProgramAccessUnitScan.ChunkMinimum;

    /// <summary>The bytes of a chunk a scan test uses: the minimum and the bytes of a start code.</summary>
    private const int ShortChunk = Chunk + 3;

    /// <summary>The offset a scan test gives its chunks in the stream.</summary>
    private const long ChunkPosition = 100;

    /// <summary>The bytes of a chunk with no start code that the next one is read back from the end of: a start code and its zero byte less one.</summary>
    private const int ChunkResume = ShortChunk - 4;

    /// <summary>The offset of the first start code of the three byte start code test, after two bytes of junk and one of the slice.</summary>
    private const int ShortCodeOffset = 3;

    /// <summary>The bytes of a start code kept at the end of a stream, without its header.</summary>
    private const int StartCodeTail = 3;

    /// <summary>The bytes of a start code kept at the end of a stream, with its header.</summary>
    private const int StartCodeAndHeaderTail = 4;

    /// <summary>Gets an access unit delimiter.</summary>
    private static ReadOnlySpan<byte> Delimiter => [0, 0, 0, 1, 0x09, 0xF0];

    /// <summary>Gets a sequence parameter set.</summary>
    private static ReadOnlySpan<byte> SequenceSet => [0, 0, 0, 1, 0x67, 0x42];

    /// <summary>Gets a picture parameter set.</summary>
    private static ReadOnlySpan<byte> PictureSet => [0, 0, 0, 1, 0x68, 0xCE];

    /// <summary>Gets a coded slice that starts at the first macroblock, as the first slice of a picture does.</summary>
    private static ReadOnlySpan<byte> FirstSlice => [0, 0, 0, 1, 0x41, 0x88, 0x00];

    /// <summary>Gets a coded slice that starts further in, as a later slice of a picture does.</summary>
    private static ReadOnlySpan<byte> LaterSlice => [0, 0, 0, 1, 0x41, 0x15, 0x00];

    /// <summary>Gets a slice of an instantaneous decoding refresh picture at its first macroblock.</summary>
    private static ReadOnlySpan<byte> RefreshSlice => [0, 0, 0, 1, 0x65, 0x88, 0x00];

    /// <summary>Gets a unit with the forbidden bit set in its header.</summary>
    private static ReadOnlySpan<byte> Forbidden => [0, 0, 0, 1, 0xE1, 0x88, 0x00];

    /// <summary>Gets a slice written with a three byte start code.</summary>
    private static ReadOnlySpan<byte> ShortCodeSlice => [0xAA, 0, 0, 1, 0x41, 0x88, 0x00];

    /// <summary>Gets the cases of the timing test.</summary>
    /// <returns>The cases: the time each unit's packet gave and the time each unit gets.</returns>
    public static IEnumerable<Func<MpegProgramTimedCase>> TimedCases()
    {
        yield return static () => new([null, null], [null, null]);
        yield return static () => new(
            [StartTicks, null, null, StartTicks + ThreePictureTicks, null, null],
            [StartTicks, StartTicks + PictureTicks, StartTicks + TwoPictureTicks, StartTicks + ThreePictureTicks, StartTicks + FourPictureTicks, StartTicks + FivePictureTicks]);
        yield return static () => new(
            [null, null, StartTicks, null, StartTicks + TwoPictureTicks],
            [StartTicks - TwoPictureTicks, StartTicks - PictureTicks, StartTicks, StartTicks + PictureTicks, StartTicks + TwoPictureTicks]);
        yield return static () => new([StartTicks, null, null], [StartTicks, StartTicks, StartTicks]);
        yield return static () => new([ClockPeriod - PictureTicks, null, PictureTicks], [ClockPeriod - PictureTicks, 0, PictureTicks]);
        yield return static () => new([StartTicks, null, StartTicks + TwoPictureTicks + 1], [StartTicks, StartTicks + PictureTicks, StartTicks + TwoPictureTicks + 1]);
        yield return static () => new(
            [null, EarlyTicks, EarlyTicks + PictureTicks],
            [ClockPeriod - PictureTicks + EarlyTicks, EarlyTicks, EarlyTicks + PictureTicks]);
    }

    /// <summary>Checks that access unit delimiters start access units, and that parameter sets after a delimiter do not start another.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_Delimiters_StartTheAccessUnits()
    {
        var head = Join(Delimiter.ToArray(), SequenceSet.ToArray(), PictureSet.ToArray(), RefreshSlice.ToArray());
        var stream = Join(head, Delimiter.ToArray(), FirstSlice.ToArray(), Delimiter.ToArray(), FirstSlice.ToArray());
        var starts = Starts(Split(stream, new MpegProgramTestPiece(stream.Length, null)));
        await Assert.That(starts).IsEquivalentTo(new long[] { 0, head.Length, head.Length + UnitLength });
    }

    /// <summary>Checks that a first slice after a slice starts an access unit, and a slice that starts further in does not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_NoDelimiters_StartsAtEachFirstSlice()
    {
        var head = Join(SequenceSet.ToArray(), PictureSet.ToArray(), RefreshSlice.ToArray(), LaterSlice.ToArray());
        var stream = Join(head, FirstSlice.ToArray(), LaterSlice.ToArray(), FirstSlice.ToArray());
        var starts = Starts(Split(stream, new MpegProgramTestPiece(stream.Length, null)));
        await Assert.That(starts).IsEquivalentTo(new long[] { 0, head.Length, head.Length + FirstSlice.Length + LaterSlice.Length });
    }

    /// <summary>Checks that supplemental information, parameter sets and the prefix units after a slice start an access unit, and that other units do not.</summary>
    /// <param name="header">The network abstraction layer unit header byte of the unit after a slice.</param>
    /// <param name="starts">Whether the unit starts an access unit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x06, true)]
    [Arguments(0x07, true)]
    [Arguments(0x08, true)]
    [Arguments(0x6E, true)]
    [Arguments(0x70, true)]
    [Arguments(0x72, true)]
    [Arguments(0x0C, false)]
    [Arguments(0x6D, false)]
    [Arguments(0x73, false)]
    public async Task Split_UnitAfterASlice_StartsAnAccessUnitWhenItIsAHeader(int header, bool starts)
    {
        byte[] unit = [0, 0, 0, 1, (byte)header, 0x00];
        var stream = Join(FirstSlice.ToArray(), unit, FirstSlice.ToArray());
        var found = Starts(Split(stream, new MpegProgramTestPiece(stream.Length, null)));

        // A header starts the second access unit, so the slice after it does not; any other unit leaves the second slice to start it.
        await Assert.That(found.Length).IsEqualTo(TwoUnits);
        await Assert.That(found[1]).IsEqualTo(starts ? FirstSlice.Length : FirstSlice.Length + unit.Length);
    }

    /// <summary>Checks that a unit with the forbidden bit set is not a unit and changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_ForbiddenBit_IsIgnored()
    {
        var stream = Join(FirstSlice.ToArray(), Forbidden.ToArray(), FirstSlice.ToArray());
        var starts = Starts(Split(stream, new MpegProgramTestPiece(stream.Length, null)));
        await Assert.That(starts).IsEquivalentTo(new long[] { 0, FirstSlice.Length + Forbidden.Length });
    }

    /// <summary>Checks a three byte start code, which has no zero byte before it, and bytes before the first start code.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_ThreeByteStartCodes_StartAtTheCode()
    {
        var stream = Join([0x11, 0x22], ShortCodeSlice.ToArray(), ShortCodeSlice.ToArray());
        var starts = Starts(Split(stream, new MpegProgramTestPiece(stream.Length, null)));
        await Assert.That(starts).IsEquivalentTo(new long[] { ShortCodeOffset, ShortCodeOffset + ShortCodeSlice.Length });
    }

    /// <summary>Checks a stream that begins with a three byte start code, which has nothing before it to hold a zero byte.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_StartCodeAtTheStartOfTheStream_StartsAtZero()
    {
        byte[] stream = [0, 0, 1, 0x41, 0x88, 0x00];
        var starts = Starts(Split(stream, new MpegProgramTestPiece(stream.Length, null)));
        await Assert.That(starts.Length).IsEqualTo(1);
        await Assert.That(starts[0]).IsEqualTo(0);
    }

    /// <summary>Checks streams that end in a start code, or in a start code and a header.</summary>
    /// <param name="tail">The bytes of the start code kept at the end.</param>
    /// <param name="units">The access units found.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(StartCodeTail, 1)]
    [Arguments(StartCodeAndHeaderTail, TwoUnits)]
    public async Task Split_StreamEndingInAStartCode_ReadsWhatIsThere(int tail, int units)
    {
        var stream = Join(FirstSlice.ToArray(), Delimiter.Slice(1, tail).ToArray());
        var starts = Starts(Split(stream, new MpegProgramTestPiece(stream.Length, null)));
        await Assert.That(starts.Length).IsEqualTo(units);
    }

    /// <summary>Checks the times given to access units: only the first to start in a packet has the packet's time, and the others are counted from the times around them.</summary>
    /// <param name="scenario">The time of the packet of each access unit and the times the access units get.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(TimedCases))]
    public async Task Split_PacketTimes_GiveEveryAccessUnitATime(MpegProgramTimedCase scenario)
    {
        var unit = Join(Delimiter.ToArray(), FirstSlice.ToArray());
        var stream = Join([.. scenario.Stamps.Select(_ => unit)]);
        var pieces = scenario.Stamps.Select(static stamp => new MpegProgramTestPiece(UnitLength, stamp)).ToArray();
        var times = Split(stream, pieces).Select(static unit => unit.PresentationTimestamp).ToArray();
        await Assert.That(times).IsEquivalentTo(scenario.Expected);
    }

    /// <summary>Checks that a packet that holds two access units times the first, and the second is timed from the packets around it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_TwoAccessUnitsInAPacket_TimesTheSecondFromTheNeighbours()
    {
        var unit = Join(Delimiter.ToArray(), FirstSlice.ToArray());
        var stream = Join(unit, unit, unit);
        var pieces = new[] { new MpegProgramTestPiece(TwoUnitsLength, StartTicks), new MpegProgramTestPiece(UnitLength, StartTicks + TwoPictureTicks) };
        var times = Split(stream, pieces).Select(static unit => unit.PresentationTimestamp).ToArray();
        await Assert.That(times).IsEquivalentTo(new long?[] { StartTicks, StartTicks + PictureTicks, StartTicks + TwoPictureTicks });
    }

    /// <summary>Checks that a long stream is cut into the same access units whatever chunks the window reads it in.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_LongStream_FindsEveryAccessUnit()
    {
        var unit = Join(Delimiter.ToArray(), FirstSlice.ToArray(), new byte[LongUnitLength - UnitLength]);
        var stream = Join([.. Enumerable.Repeat(unit, LongUnits)]);
        var pieces = Enumerable.Range(0, (stream.Length / LongPieceLength) + 1)
            .Select(index => new MpegProgramTestPiece(Math.Min(LongPieceLength, stream.Length - (index * LongPieceLength)), null))
            .Where(static piece => piece.Length > 0)
            .ToArray();
        var starts = Starts(Split(stream, pieces));
        await Assert.That(starts.Length).IsEqualTo(LongUnits);
        await Assert.That(starts.Select(static (start, index) => start == (long)index * LongUnitLength).All(static same => same)).IsTrue();
    }

    /// <summary>Checks that a cancelled token stops the split.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_CancelledToken_Throws()
    {
        var unit = Join(Delimiter.ToArray(), FirstSlice.ToArray());
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => Split(unit, source.Token, new MpegProgramTestPiece(unit.Length, null))).Throws<OperationCanceledException>();
    }

    /// <summary>Checks the scan on chunks that stop at awkward places.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Scan_AwkwardChunks_ResumeWhereTheirLastUnitCouldBeSplit()
    {
        var segments = Segment();
        var starts = new ContainerPooledList<MpegTsUnit>();
        var scan = new MpegProgramAccessUnitScan(segments, starts);

        // No start code: keep the last bytes in case one is split.
        await Assert.That(scan.Scan(new byte[ShortChunk], ChunkPosition, false)).IsEqualTo(ChunkPosition + ChunkResume);

        // A start code too near the end to read the unit: read again from just before it.
        var near = new byte[ShortChunk];
        near[^1] = 1;
        await Assert.That(scan.Scan(near, ChunkPosition, false)).IsEqualTo(ChunkPosition + Chunk - 1);
        await Assert.That(starts.Count).IsEqualTo(0);

        // A start code that ends the stream, and one whose header ends it.
        await Assert.That(scan.Scan([0x07, 0, 0, 1], ChunkPosition, true)).IsGreaterThan(ChunkPosition);
        await Assert.That(starts.Count).IsEqualTo(0);
        _ = scan.Scan([0x07, 0, 0, 1, 0x41], ChunkPosition, true);
        await Assert.That(starts.Count).IsEqualTo(1);
        await Assert.That(starts.Items[0].StreamOffset).IsEqualTo(ChunkPosition + 1);

        // A zero byte before the start code belongs to the unit.
        _ = scan.Scan([0x07, 0, 0, 0, 1, 0x09, 0xF0], ChunkPosition + UnitLength, true);
        await Assert.That(starts.Items[1].StreamOffset).IsEqualTo(ChunkPosition + UnitLength + 1);
        starts.Return();
        segments.Return();
    }

    /// <summary>Makes a list of one payload that covers the offsets the scan tests use.</summary>
    /// <returns>The list, which the test gives back.</returns>
    private static ContainerPooledList<MpegProgramVideoSegment> Segment()
    {
        var segments = new ContainerPooledList<MpegProgramVideoSegment>();
        segments.Add(new(0, 0, LongUnits * LongUnitLength, null));
        return segments;
    }

    /// <summary>Gets the offsets of units.</summary>
    /// <param name="units">The units.</param>
    /// <returns>Their stream offsets.</returns>
    private static long[] Starts(List<MpegTsUnit> units) => [.. units.Select(static unit => unit.StreamOffset)];

    /// <summary>Splits a stream into access units with a token that is not cancelled.</summary>
    /// <param name="stream">The stream, which is also what the payloads are read from.</param>
    /// <param name="pieces">The payloads the stream is made of, in order.</param>
    /// <returns>The access units' starts.</returns>
    private static List<MpegTsUnit> Split(byte[] stream, params MpegProgramTestPiece[] pieces) => Split(stream, CancellationToken.None, pieces);

    /// <summary>Splits a stream into access units.</summary>
    /// <param name="stream">The stream, which is also what the payloads are read from.</param>
    /// <param name="cancellationToken">Cancels the split.</param>
    /// <param name="pieces">The payloads the stream is made of, in order.</param>
    /// <returns>The access units' starts.</returns>
    private static List<MpegTsUnit> Split(byte[] stream, CancellationToken cancellationToken, params MpegProgramTestPiece[] pieces)
    {
        var data = new MpegTsStreamData(new(0, MpegTsStreamTypes.H264));
        var offset = 0;
        foreach (var piece in pieces)
        {
            data.Start(offset, piece.Length, piece.Timestamp, false);
            offset += piece.Length;
        }

        using var memory = new MemoryStream(stream);
        using var elementary = new MpegProgramVideoStream(memory, data.Segments);
        var window = new FileWindow(elementary);
        try
        {
            MpegProgramAccessUnits.Split(data, window, cancellationToken);
            return [.. data.Units.Items.ToArray()];
        }
        finally
        {
            window.Release();
            data.Return(false);
        }
    }
}
