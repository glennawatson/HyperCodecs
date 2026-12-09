// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests how the sample tables of a track give its samples.</summary>
public sealed class Mp4SampleTablesTests
{
    /// <summary>The samples of the test track.</summary>
    private const int Samples = 3;

    /// <summary>The size of each sample of the test track.</summary>
    private const int SampleSize = 4;

    /// <summary>The width and height of the test video.</summary>
    private const int Side = 64;

    /// <summary>More samples than the pooled arrays hold at first.</summary>
    private const int ManySamples = 1500;

    /// <summary>A sample count that is more than any file may hold.</summary>
    private const int TooManySamples = int.MaxValue;

    /// <summary>The track id of the companion track.</summary>
    private const int CompanionIdentifier = 2;

    /// <summary>The track run flags of nothing.</summary>
    private const int NoFlags = 0;

    /// <summary>The bytes of the AAC decoder specific information.</summary>
    private static readonly byte[] AacSpecific = [0x12, 0x10];

    /// <summary>The bytes of a configuration box.</summary>
    private static readonly byte[] Configuration = [0x01, 0x02, 0x03];

    /// <summary>The numbers of the sample sizes of a track with a size for every sample.</summary>
    private static readonly int[] SyncSamples = [1, Samples];

    /// <summary>Checks that every sample of a track with one fixed sample size has that size and no size table follows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_FixedSampleSize_GivesEverySampleThatSize()
    {
        var sizes = Mp4TestBoxes.FullBox("stsz", 0, NoFlags, Mp4TestBoxes.Number(SampleSize, Samples));
        var packets = Read(Track() with { OmittedBoxes = ["stsz"], ExtraBoxes = [sizes] });
        await Assert.That(packets.Count(static packet => packet.Track == 0)).IsEqualTo(Samples);
        await Assert.That(packets.TrueForAll(static packet => packet.Size == SampleSize)).IsTrue();
    }

    /// <summary>Checks that a size box that is too short, or says too many samples for its table, gives no samples.</summary>
    /// <param name="count">The sample count the size box claims.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(TooManySamples)]
    [Arguments(Samples)]
    public async Task Open_SizeBoxThatCannotHoldItsCount_GivesNoSamples(int count)
    {
        var sizes = Mp4TestBoxes.FullBox("stsz", 0, NoFlags, Mp4TestBoxes.Number(0), Mp4TestBoxes.Signed(count), Mp4TestBoxes.Signed(SampleSize));
        var packets = Read(Track() with { OmittedBoxes = ["stsz"], ExtraBoxes = [sizes] });
        await Assert.That(packets.TrueForAll(static packet => packet.Track == 1)).IsTrue();
    }

    /// <summary>Checks that a size box without its count gives no samples.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SizeBoxWithoutACount_GivesNoSamples()
    {
        var packets = Read(Track() with { OmittedBoxes = ["stsz"], ExtraBoxes = [Mp4TestBoxes.FullBox("stsz", 0, NoFlags, Mp4TestBoxes.Number(0))] });
        await Assert.That(packets.TrueForAll(static packet => packet.Track == 1)).IsTrue();
    }

    /// <summary>Checks that tables that give fewer chunks than the samples need stop the track early.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_FewerChunksThanSamples_GivesTheSamplesThatHaveAChunk()
    {
        var chunks = Mp4TestBoxes.FullBox("stco", 0, NoFlags, Mp4TestBoxes.Number(1), Mp4TestBoxes.Number(0));
        var packets = Read(Track() with { SamplesPerChunk = 1, OmittedBoxes = ["stco"], ExtraBoxes = [chunks] });
        await Assert.That(packets.Count(static packet => packet.Track == 0)).IsEqualTo(1);
    }

    /// <summary>Checks that a sample to chunk box that is empty or too short gives no samples.</summary>
    /// <param name="empty">Whether the box has a count of no entries; otherwise it is too short to have a count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Open_SampleToChunkBoxWithoutEntries_GivesNoSamples(bool empty)
    {
        var runs = empty ? Mp4TestBoxes.FullBox("stsc", 0, NoFlags, Mp4TestBoxes.Number(0)) : Mp4TestBoxes.FullBox("stsc", 0, NoFlags);
        var packets = Read(Track() with { OmittedBoxes = ["stsc"], ExtraBoxes = [runs] });
        await Assert.That(packets.TrueForAll(static packet => packet.Track == 1)).IsTrue();
    }

    /// <summary>Checks that a track without chunk offsets gives no samples, and that 64 bit chunk offsets give them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_ChunkOffsets_AreEitherThirtyTwoOrSixtyFourBit()
    {
        var wide = Read(Track() with { WideOffsets = true, SamplesPerChunk = 1 });
        var missing = Read(Track() with { OmittedBoxes = ["stco"] });
        await Assert.That(wide.Count(static packet => packet.Track == 0)).IsEqualTo(Samples);
        await Assert.That(missing.TrueForAll(static packet => packet.Track == 1)).IsTrue();
    }

    /// <summary>Checks that a sync sample box marks only the samples it names as key samples.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SyncSampleBox_MarksOnlyTheNamedSamples()
    {
        var packets = Read(Track() with { SyncSamples = SyncSamples }).Where(static packet => packet.Track == 0).ToList();
        await Assert.That(packets.Select(static packet => packet.IsKey).SequenceEqual([true, false, true])).IsTrue();
    }

    /// <summary>Checks a track with more samples than the pooled arrays hold at first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_ManySamples_GrowsTheSampleList()
    {
        var packets = Read(Track() with { Sizes = [.. Enumerable.Repeat(1, ManySamples)] });
        await Assert.That(packets.Count(static packet => packet.Track == 0)).IsEqualTo(ManySamples);
    }

    /// <summary>Checks that a composition offset box without a count leaves the samples with no offset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_CompositionBoxWithoutACount_LeavesTheTimesAlone()
    {
        var packets = Read(Track() with { ExtraBoxes = [Mp4TestBoxes.FullBox("ctts", 0, NoFlags)] });
        await Assert.That(packets.Count(static packet => packet.Track == 0)).IsEqualTo(Samples);
    }

    /// <summary>Reads every packet of a file made from a track under test and a track that always opens.</summary>
    /// <param name="subject">The track under test.</param>
    /// <returns>The packets.</returns>
    private static List<Mp4TestPacket> Read(Mp4TestTrack subject)
    {
        var companion = new Mp4TestTrack("soun", Mp4TestSampleEntries.Audio("mp4a", 1, Side, 0, Mp4TestSampleEntries.ElementaryStream(0x40, AacSpecific))) { Identifier = CompanionIdentifier };
        return Mp4TestPacket.ReadAll(Mp4TestFile.Build(subject, companion));
    }

    /// <summary>Makes a video track of a few samples.</summary>
    /// <returns>The track.</returns>
    private static Mp4TestTrack Track() => new("vide", Mp4TestSampleEntries.Video("avc1", Side, Side, Mp4TestBoxes.Box("avcC", Configuration)));
}
