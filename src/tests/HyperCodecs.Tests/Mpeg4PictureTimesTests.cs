// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4PictureTimes"/>.</summary>
public sealed class Mpeg4PictureTimesTests
{
    /// <summary>The time increments in a second.</summary>
    private const int Resolution = 30;

    /// <summary>The quantiser of the headers.</summary>
    private const int Quantiser = 8;

    /// <summary>The time of the second anchor in the short sequences.</summary>
    private const int ShortAnchorTime = 3;

    /// <summary>The field distance between the short sequence's anchors.</summary>
    private const int ShortAnchorFields = 6;

    /// <summary>The field distance from the short sequence's first anchor to its bidirectional picture.</summary>
    private const int ShortBidirectionalFields = 2;

    /// <summary>The time of a bidirectional picture after the short sequence's second anchor.</summary>
    private const int LateTime = 5;

    /// <summary>The time of the second anchor in the long sequence.</summary>
    private const int LongAnchorTime = 8;

    /// <summary>The time of the first bidirectional picture of the long sequence, which sets its frame distance.</summary>
    private const int LongMiddleTime = 4;

    /// <summary>The time of the third anchor of the long sequence.</summary>
    private const int LongNextAnchorTime = 16;

    /// <summary>The time of the bidirectional picture that is too close to the long sequence's second anchor.</summary>
    private const int LongCloseTime = 9;

    /// <summary>The field distance that stands in for the anchors when times are inconsistent.</summary>
    private const int FallbackAnchorFields = 4;

    /// <summary>The time increment of the first predicted picture of the spaced sequence.</summary>
    private const int SpacedAnchorTime = 6;

    /// <summary>The time increment of the first bidirectional picture of the spaced sequence.</summary>
    private const int SpacedFirstMiddle = 2;

    /// <summary>The time increment of the second predicted picture of the spaced sequence.</summary>
    private const int SpacedNextAnchorTime = 12;

    /// <summary>The time increment of the second bidirectional picture of the spaced sequence.</summary>
    private const int SpacedSecondMiddle = 9;

    /// <summary>The distance between the anchors in field periods when the first frame distance is kept.</summary>
    private const int KeptAnchorFields = 6;

    /// <summary>The distance to the bidirectional picture in field periods when the first frame distance is kept.</summary>
    private const int KeptBidirectionalFields = 4;

    /// <summary>The distance between the anchors in field periods when the frame distance is found again.</summary>
    private const int FoundAnchorFields = 4;

    /// <summary>The distance to the bidirectional picture in field periods when the frame distance is found again.</summary>
    private const int FoundBidirectionalFields = 2;

    /// <summary>Checks that an anchor picture sets the distance from the previous anchor.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Update_AnchorPictures_SetTheAnchorDistance()
    {
        var times = new Mpeg4PictureTimes();

        await Assert.That(times.Update(Header(Mpeg4PictureType.Intra, 0, 0), Resolution, true)).IsTrue();
        await Assert.That(times.Update(Header(Mpeg4PictureType.Predictive, 0, ShortAnchorTime), Resolution, true)).IsTrue();
        await Assert.That(times.AnchorDistance).IsEqualTo(ShortAnchorTime);

        await Assert.That(times.Update(Header(Mpeg4PictureType.Predictive, 1, ShortAnchorTime), Resolution, true)).IsTrue();
        await Assert.That(times.AnchorDistance).IsEqualTo(Resolution);
    }

    /// <summary>Checks that a bidirectional picture between two anchors gets its distances in frames and fields.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Update_BidirectionalPicture_SetsTheDistances()
    {
        var times = ShortSequence();

        var accepted = times.Update(Header(Mpeg4PictureType.Bidirectional, 0, 1), Resolution, false);

        await Assert.That(accepted).IsTrue();
        await Assert.That(times.BidirectionalDistance).IsEqualTo(1);
        await Assert.That(times.AnchorFieldDistance).IsEqualTo(ShortAnchorFields);
        await Assert.That(times.BidirectionalFieldDistance).IsEqualTo(ShortBidirectionalFields);
    }

    /// <summary>Checks that the distance between frames is found again after the frame distance is forgotten, as a layer header asks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForgetFrameDistance_NextBidirectionalPicture_FindsTheDistanceAgain()
    {
        var times = new Mpeg4PictureTimes();
        _ = times.Update(Header(Mpeg4PictureType.Intra, 0, 0), Resolution, true);
        _ = times.Update(Header(Mpeg4PictureType.Predictive, 0, SpacedAnchorTime), Resolution, true);
        _ = times.Update(Header(Mpeg4PictureType.Bidirectional, 0, SpacedFirstMiddle), Resolution, true);
        _ = times.Update(Header(Mpeg4PictureType.Predictive, 0, SpacedNextAnchorTime), Resolution, true);

        var kept = new Mpeg4PictureTimes();
        _ = kept.Update(Header(Mpeg4PictureType.Intra, 0, 0), Resolution, true);
        _ = kept.Update(Header(Mpeg4PictureType.Predictive, 0, SpacedAnchorTime), Resolution, true);
        _ = kept.Update(Header(Mpeg4PictureType.Bidirectional, 0, SpacedFirstMiddle), Resolution, true);
        _ = kept.Update(Header(Mpeg4PictureType.Predictive, 0, SpacedNextAnchorTime), Resolution, true);
        times.ForgetFrameDistance();

        _ = kept.Update(Header(Mpeg4PictureType.Bidirectional, 0, SpacedSecondMiddle), Resolution, true);
        _ = times.Update(Header(Mpeg4PictureType.Bidirectional, 0, SpacedSecondMiddle), Resolution, true);

        await Assert.That(kept.AnchorFieldDistance).IsEqualTo(KeptAnchorFields);
        await Assert.That(kept.BidirectionalFieldDistance).IsEqualTo(KeptBidirectionalFields);
        await Assert.That(times.AnchorFieldDistance).IsEqualTo(FoundAnchorFields);
        await Assert.That(times.BidirectionalFieldDistance).IsEqualTo(FoundBidirectionalFields);
    }

    /// <summary>Checks that a bidirectional picture outside the anchors is skipped.</summary>
    /// <param name="increment">The time increment of the bidirectional picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(LateTime)]
    public async Task Update_BidirectionalPictureOutsideTheAnchors_IsSkipped(int increment)
    {
        var times = ShortSequence();

        await Assert.That(times.Update(Header(Mpeg4PictureType.Bidirectional, 0, increment), Resolution, true)).IsFalse();
    }

    /// <summary>Checks that a bidirectional picture with an unusable field distance falls back to fixed distances, and is skipped only when interlaced.</summary>
    /// <param name="progressive">Whether the layer is progressive.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Update_UnusableFieldDistance_FallsBackAndSkipsOnlyInterlacedPictures(bool progressive)
    {
        var times = new Mpeg4PictureTimes();
        _ = times.Update(Header(Mpeg4PictureType.Intra, 0, 0), Resolution, progressive);
        _ = times.Update(Header(Mpeg4PictureType.Predictive, 0, LongAnchorTime), Resolution, progressive);
        _ = times.Update(Header(Mpeg4PictureType.Bidirectional, 0, LongMiddleTime), Resolution, progressive);
        _ = times.Update(Header(Mpeg4PictureType.Predictive, 0, LongNextAnchorTime), Resolution, progressive);

        var accepted = times.Update(Header(Mpeg4PictureType.Bidirectional, 0, LongCloseTime), Resolution, progressive);

        await Assert.That(accepted).IsEqualTo(progressive);
        await Assert.That(times.BidirectionalFieldDistance).IsEqualTo(ShortBidirectionalFields);
        await Assert.That(times.AnchorFieldDistance).IsEqualTo(FallbackAnchorFields);
    }

    /// <summary>Checks that reset forgets every time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_ForgetsTheTimes()
    {
        var times = ShortSequence();
        _ = times.Update(Header(Mpeg4PictureType.Bidirectional, 0, 1), Resolution, true);

        times.Reset();

        await Assert.That(times.AnchorDistance).IsEqualTo(0);
        await Assert.That(times.BidirectionalDistance).IsEqualTo(0);
        await Assert.That(times.AnchorFieldDistance).IsEqualTo(0);
        await Assert.That(times.BidirectionalFieldDistance).IsEqualTo(0);
    }

    /// <summary>Makes times that have taken in an intra picture and a predicted picture a few increments later.</summary>
    /// <returns>The times.</returns>
    private static Mpeg4PictureTimes ShortSequence()
    {
        var times = new Mpeg4PictureTimes();
        _ = times.Update(Header(Mpeg4PictureType.Intra, 0, 0), Resolution, true);
        _ = times.Update(Header(Mpeg4PictureType.Predictive, 0, ShortAnchorTime), Resolution, true);
        return times;
    }

    /// <summary>Makes a coded picture header with a time.</summary>
    /// <param name="type">The coding type.</param>
    /// <param name="moduloTimeBase">The whole seconds since the previous picture.</param>
    /// <param name="increment">The time increment.</param>
    /// <returns>The header.</returns>
    private static Mpeg4PlaneHeader Header(Mpeg4PictureType type, int moduloTimeBase, int increment) =>
        new(type, moduloTimeBase, increment, true, false, 0, false, false, default, Quantiser, 1, 1);
}
