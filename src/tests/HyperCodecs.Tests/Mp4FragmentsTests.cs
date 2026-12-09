// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests how movie fragments add samples to the tracks of a movie.</summary>
public sealed class Mp4FragmentsTests
{
    /// <summary>The ticks of a media second.</summary>
    private const int Tick = 1000;

    /// <summary>The bytes of media data after each fragment.</summary>
    private const int DataBytes = 64;

    /// <summary>The track header flags of every optional field: base offset, description index, duration, size and flags.</summary>
    private const int AllHeaderFields = 0x3B;

    /// <summary>The track header flags of a default duration, size and flags.</summary>
    private const int DefaultFields = 0x38;

    /// <summary>The track header flag of a base data offset.</summary>
    private const int BaseOffsetFlag = 0x01;

    /// <summary>The track run flags of a data offset, first sample flags and a duration, size, flags and composition offset per sample.</summary>
    private const int AllRunFields = 0xF05;

    /// <summary>The track run flags of a data offset and first sample flags.</summary>
    private const int FirstFlagsRun = 0x05;

    /// <summary>The track run flags of a data offset, a duration and a size per sample.</summary>
    private const int DurationAndSizeRun = 0x301;

    /// <summary>The sample flags of a sample that is not a sync sample.</summary>
    private const int NonSync = 0x10000;

    /// <summary>The length of a default sample in ticks.</summary>
    private const int DefaultDuration = 2000;

    /// <summary>The size of a default sample.</summary>
    private const int DefaultSize = 4;

    /// <summary>The size of the samples of the fragments.</summary>
    private const int SampleSize = 8;

    /// <summary>The decode time that a track fragment decode time box gives.</summary>
    private const int DecodeTime = 5000;

    /// <summary>The composition offset of the second sample.</summary>
    private const int Composition = 500;

    /// <summary>The track id of a track that holds nothing this reader plays.</summary>
    private const int UnknownTrack = 3;

    /// <summary>The track id that no track has.</summary>
    private const int MissingTrack = 99;

    /// <summary>The bytes of a track extends box after its box header: version, flags and five numbers.</summary>
    private const int TrexBytes = 24;

    /// <summary>The number of samples in a run of two.</summary>
    private const int Pair = 2;

    /// <summary>The sample count of a run of three.</summary>
    private const int Triple = 3;

    /// <summary>The sample flags that say a sample is the first of its run.</summary>
    private static readonly int[] FirstFlags = [NonSync];

    /// <summary>The bytes of a configuration box.</summary>
    private static readonly byte[] Configuration = [0x01, 0x02, 0x03];

    /// <summary>Checks a track header and a track run that carry every optional field.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_EveryOptionalField_GivesTheSamplesWithTheirOwnValues()
    {
        var header = Mp4TestBoxes.FullBox("tfhd", 0, AllHeaderFields, Mp4TestBoxes.Number(1), Mp4TestBoxes.Long(0), Mp4TestBoxes.Number(1, DefaultDuration, DefaultSize, 0));
        var decode = Mp4TestBoxes.FullBox("tfdt", 1, 0, Mp4TestBoxes.Long(DecodeTime));
        var run = Run(AllRunFields, FirstFlags, Pair, Sample(Tick, SampleSize, 0, 0), Sample(Tick, SampleSize, NonSync, Composition));
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(Movie(Fragment(header, decode, run))));
        await Assert.That(packets.Count).IsEqualTo(Pair);
        await Assert.That(packets[0]).IsEqualTo(new(0, (double)DecodeTime / Tick, SampleSize, true));
        await Assert.That(packets[1]).IsEqualTo(new(0, (double)(DecodeTime + Tick + Composition) / Tick, SampleSize, false));
    }

    /// <summary>Checks that the first sample flags apply to the first sample only, and only when the run says so.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_FirstSampleFlags_ApplyToTheFirstSampleOfARunWithThem()
    {
        var header = Mp4TestBoxes.FullBox("tfhd", 0, DefaultFields, Mp4TestBoxes.Number(1, DefaultDuration, SampleSize, 0));
        var decode = Mp4TestBoxes.FullBox("tfdt", 0, 0, Mp4TestBoxes.Number(0));
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(Movie(Fragment(header, decode, Run(FirstFlagsRun, FirstFlags, Pair), Run(1, [], 1)))));
        packets.Sort(static (first, second) => first.Time.CompareTo(second.Time));
        await Assert.That(packets.Select(static packet => packet.IsKey).SequenceEqual([false, true, true])).IsTrue();
        await Assert.That(packets.Count).IsEqualTo(Triple);
        await Assert.That(packets[1].Time).IsEqualTo((double)DefaultDuration / Tick);
        await Assert.That(packets[Pair].Time).IsEqualTo((double)(Pair * DefaultDuration) / Tick);
    }

    /// <summary>Checks that track fragments that name no readable track add nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_TrackFragmentsThatNameNoReadableTrack_AreIgnored()
    {
        var unreadable = new Mp4TestTrack("soun", Mp4TestSampleEntries.Audio("ac-3", Pair, DefaultDuration, 0)) { Identifier = UnknownTrack, Sizes = [] };
        var sample = Run(DurationAndSizeRun, [], 1, Mp4TestBoxes.Signed(Tick, SampleSize));
        var trailing = Mp4TestBoxes.Join(
            Fragment(Mp4TestBoxes.FullBox("tfhd", 0, 0, Mp4TestBoxes.Number(1)), sample),
            Fragment(Mp4TestBoxes.FullBox("tfhd", 0, 0, Mp4TestBoxes.Number(MissingTrack)), sample),
            Fragment(Mp4TestBoxes.FullBox("tfhd", 0, 0, Mp4TestBoxes.Number(UnknownTrack)), sample),
            Fragment(Mp4TestBoxes.FullBox("tfhd", 0, 0)),
            Fragment(sample),
            Fragment(Mp4TestBoxes.Box("free")));
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(new Mp4TestMovie(Track(1), unreadable) { Trailing = trailing }));
        await Assert.That(packets.Count).IsEqualTo(1);
        await Assert.That(packets[0].Track).IsEqualTo(0);
    }

    /// <summary>Checks that the defaults of the movie extends box fill what a track fragment does not say.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_TrackExtendsDefaults_FillWhatTheFragmentLeavesOut()
    {
        var trex = Mp4TestBoxes.FullBox("trex", 0, 0, Mp4TestBoxes.Number(1, 1, DefaultDuration, DefaultSize, 0));
        var other = Mp4TestBoxes.FullBox("trex", 0, 0, Mp4TestBoxes.Number(MissingTrack, 1, DefaultDuration, DefaultSize, NonSync));
        var shortTrex = Mp4TestBoxes.Box("trex", Mp4TestBoxes.Zeros(TrexBytes - 1));
        var fragment = Fragment(Mp4TestBoxes.FullBox("tfhd", 0, 0, Mp4TestBoxes.Number(1)), Run(1, [], Pair));
        var movie = new Mp4TestMovie(Track(1)) { Extras = [Mp4TestBoxes.Box("mvex", Mp4TestBoxes.Box("mehd"), trex, other, shortTrex)], Trailing = fragment };
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(movie));
        await Assert.That(packets.Count).IsEqualTo(Pair);
        await Assert.That(packets.TrueForAll(static packet => packet.Size == DefaultSize)).IsTrue();
        await Assert.That(packets[1].Time).IsEqualTo((double)DefaultDuration / Tick);
    }

    /// <summary>Checks that a movie extends box is optional and a base data offset is taken from the header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_FragmentWithoutTrackExtends_StillReadsItsOwnValues()
    {
        var header = Mp4TestBoxes.FullBox("tfhd", 0, BaseOffsetFlag, Mp4TestBoxes.Number(1), Mp4TestBoxes.Long(0));
        var fragment = Fragment(header, Run(DurationAndSizeRun, [], 1, Mp4TestBoxes.Signed(Tick, SampleSize)));
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(new Mp4TestMovie(Track(1)) { Trailing = fragment }));
        await Assert.That(packets.Count).IsEqualTo(1);
    }

    /// <summary>Makes a movie with one video track that has no samples of its own, followed by fragments.</summary>
    /// <param name="fragments">The boxes after the movie box.</param>
    /// <returns>The movie.</returns>
    private static Mp4TestMovie Movie(byte[] fragments) => new(Track(1)) { Trailing = fragments };

    /// <summary>Makes a video track without samples.</summary>
    /// <param name="identifier">The track id.</param>
    /// <returns>The track.</returns>
    private static Mp4TestTrack Track(int identifier) =>
        new("vide", Mp4TestSampleEntries.Video("avc1", DataBytes, DataBytes, Mp4TestBoxes.Box("avcC", Configuration))) { Identifier = identifier, Sizes = [] };

    /// <summary>Makes a movie fragment box with one track fragment, followed by media data.</summary>
    /// <param name="parts">The parts of the track fragment.</param>
    /// <returns>The boxes.</returns>
    private static byte[] Fragment(params byte[][] parts) =>
        Mp4TestBoxes.Join(
            Mp4TestBoxes.Box("moof", Mp4TestBoxes.FullBox("mfhd", 0, 0, Mp4TestBoxes.Number(1)), Mp4TestBoxes.Box("traf", parts)),
            Mp4TestBoxes.Box("mdat", Mp4TestBoxes.Zeros(DataBytes)));

    /// <summary>Makes a track run box that starts at the beginning of the file's data.</summary>
    /// <param name="flags">The flags of the box.</param>
    /// <param name="firstFlags">The first sample flags, written when the flags say so.</param>
    /// <param name="count">The sample count.</param>
    /// <param name="samples">The samples written one after another, each with the fields the flags say.</param>
    /// <returns>The box.</returns>
    private static byte[] Run(int flags, int[] firstFlags, int count, params byte[][] samples) =>
        Mp4TestBoxes.FullBox(
            "trun",
            0,
            flags,
            Mp4TestBoxes.Number((uint)count),
            (flags & 1) != 0 ? Mp4TestBoxes.Signed(0) : [],
            (flags & FirstFlagsRun & ~1) != 0 ? Mp4TestBoxes.Signed(firstFlags) : [],
            Mp4TestBoxes.Join(samples));

    /// <summary>Writes the four numbers a sample can have in a track run.</summary>
    /// <param name="duration">The duration.</param>
    /// <param name="size">The size.</param>
    /// <param name="flags">The sample flags.</param>
    /// <param name="composition">The composition offset.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Sample(int duration, int size, int flags, int composition) => Mp4TestBoxes.Signed(duration, size, flags, composition);
}
