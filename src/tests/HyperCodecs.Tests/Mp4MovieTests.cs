// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests how the movie box, its headers and its edit lists give the tracks and the times of their samples.</summary>
public sealed class Mp4MovieTests
{
    /// <summary>The time of the sample that starts half a second into the media.</summary>
    private const double HalfSecond = 0.5;

    /// <summary>The delay two empty edits of a second give.</summary>
    private const double TwoSeconds = 2.0;

    /// <summary>The samples of the test track.</summary>
    private const int Samples = 3;

    /// <summary>The width and height of the test video.</summary>
    private const int Side = 64;

    /// <summary>The start of the media that the edit list uses, in ticks.</summary>
    private const int MediaStart = 500;

    /// <summary>The length of the empty edit, in movie ticks.</summary>
    private const int EmptyLength = 1000;

    /// <summary>The length of the edit that shows the media, in movie ticks.</summary>
    private const int MediaLength = 3000;

    /// <summary>The number of edits the list claims.</summary>
    private const uint ClaimedEdits = 5;

    /// <summary>The bytes of a configuration box.</summary>
    private static readonly byte[] Configuration = [0x01, 0x02, 0x03];

    /// <summary>Checks that a movie header with a time scale of zero falls back to the default scale.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_MovieHeaderWithoutAScale_UsesTheDefaultScale()
    {
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(new Mp4TestMovie(Track()) { Scale = 0 }));
        await Assert.That(packets.Count).IsEqualTo(Samples);
    }

    /// <summary>Checks the headers that have 64 bit times.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_WideHeaders_GiveTheSameSamples()
    {
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(new Mp4TestMovie(Track() with { HeaderVersion = 1 }) { WideHeader = true }));
        await Assert.That(packets.Count).IsEqualTo(Samples);
        await Assert.That(packets[1].Time).IsEqualTo(1.0);
    }

    /// <summary>Checks that movie headers that are missing, empty or too short are read as having no scale.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_MissingOrShortMovieHeader_StillOpens()
    {
        var missing = Mp4TestPacket.ReadAll(Mp4TestFile.Build(new Mp4TestMovie(Track()) { OmitHeader = true }));
        var empty = Mp4TestPacket.ReadAll(Mp4TestFile.Build(new Mp4TestMovie(Track()) { HeaderOverride = Mp4TestBoxes.Box("mvhd") }));
        var shortHeader = Mp4TestPacket.ReadAll(Mp4TestFile.Build(new Mp4TestMovie(Track()) { HeaderOverride = Mp4TestBoxes.FullBox("mvhd", 0, 0) }));
        await Assert.That(missing.Count).IsEqualTo(Samples);
        await Assert.That(empty.Count).IsEqualTo(Samples);
        await Assert.That(shortHeader.Count).IsEqualTo(Samples);
    }

    /// <summary>Checks that a track header without a track id and a media header without a scale still give a track.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_ShortTrackHeaderAndNoMediaScale_UsesTheDefaults()
    {
        var track = Track() with { TrackHeader = Mp4TestBoxes.FullBox("tkhd", 0, 0), MediaScale = 0 };
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(track));
        await Assert.That(packets.Count).IsEqualTo(Samples);
        await Assert.That(packets[1].Time).IsEqualTo(1.0);
    }

    /// <summary>Checks that an empty edit followed by a media edit shifts the start of the track.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_EmptyEditThenMediaEdit_ShiftsTheSamples()
    {
        var track = Track() with { Edits = [new(EmptyLength, -1), new(MediaLength, MediaStart)] };
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(track));
        await Assert.That(packets[0].Time).IsEqualTo(HalfSecond);
    }

    /// <summary>Checks that a list of only empty edits delays the track by their length.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_OnlyEmptyEdits_DelaysTheTrack()
    {
        var track = Track() with { Edits = [new(EmptyLength, -1), new(EmptyLength, -1)] };
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(track));
        await Assert.That(packets[0].Time).IsEqualTo(TwoSeconds);
    }

    /// <summary>Checks an edit list with 64 bit numbers, whose media start is later than the first sample.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_WideEdit_StartsTheTrackInsideTheMedia()
    {
        var track = Track() with { WideEdits = true, Edits = [new(MediaLength, MediaStart)] };
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(track));
        await Assert.That(packets[0].Time).IsEqualTo(0.0);
        await Assert.That(packets[1].Time).IsEqualTo(HalfSecond);
    }

    /// <summary>Checks that an edit list whose media has no scale uses the default scale for the shift.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_MediaEditWithoutAMediaScale_UsesTheDefaultScale()
    {
        var track = Track() with { MediaScale = 0, Edits = [new(MediaLength, MediaStart)] };
        var packets = Mp4TestPacket.ReadAll(Mp4TestFile.Build(track));
        await Assert.That(packets[1].Time).IsEqualTo(HalfSecond);
    }

    /// <summary>Checks that an edit list that claims more entries than it holds, or is cut short, is read as far as it goes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_EditListShorterThanItsCount_IsReadAsFarAsItGoes()
    {
        var entry = Mp4TestBoxes.Join(Mp4TestBoxes.Number(EmptyLength), Mp4TestBoxes.Signed(-1), Mp4TestBoxes.Number(1));
        var claimed = Mp4TestBoxes.Box("edts", Mp4TestBoxes.FullBox("elst", 0, 0, Mp4TestBoxes.Number(ClaimedEdits), entry));
        var cut = Mp4TestBoxes.Box("edts", Mp4TestBoxes.FullBox("elst", 0, 0));
        var delayed = Mp4TestPacket.ReadAll(Mp4TestFile.Build(Track() with { EditsOverride = claimed }));
        var plain = Mp4TestPacket.ReadAll(Mp4TestFile.Build(Track() with { EditsOverride = cut }));
        await Assert.That(delayed[0].Time).IsEqualTo(1.0);
        await Assert.That(plain[0].Time).IsEqualTo(0.0);
    }

    /// <summary>Makes a video track of a few samples.</summary>
    /// <returns>The track.</returns>
    private static Mp4TestTrack Track() =>
        new("vide", Mp4TestSampleEntries.Video("avc1", Side, Side, Mp4TestBoxes.Box("avcC", Configuration)));
}
