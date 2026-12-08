// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests how temporal references that wrap round are put in presentation order.</summary>
public sealed class MpegVideoFileTimelineTests
{
    /// <summary>The duration of each test packet.</summary>
    private const double Duration = 0.04;

    /// <summary>A temporal reference in the middle of the range.</summary>
    private const int Middle = 500;

    /// <summary>A temporal reference near the top of the range.</summary>
    private const int Top = 1_000;

    /// <summary>A small temporal reference, which comes after the top one when the count has wrapped.</summary>
    private const int Wrapped = 10;

    /// <summary>A temporal reference that is far above the latest one, which belongs to the range before.</summary>
    private const int Before = 900;

    /// <summary>The first packet in the test.</summary>
    private const int First = 0;

    /// <summary>The second packet in the test.</summary>
    private const int Second = 1;

    /// <summary>The third packet in the test.</summary>
    private const int Third = 2;

    /// <summary>Checks that a count that wraps round to a small number is shown after the larger numbers before it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AssignTimes_CountWrapsForwards_ShowsTheWrappedPictureLast()
    {
        var timeline = new MpegVideoFileTimeline();
        timeline.Record(Middle, First);
        timeline.Record(Top, Second);
        timeline.Record(Wrapped, Third);
        var packets = Packets();
        timeline.AssignTimes(packets, CancellationToken.None);
        await Assert.That(packets[Second].Time).IsGreaterThan(packets[First].Time);
        await Assert.That(packets[Third].Time).IsGreaterThan(packets[Second].Time);
    }

    /// <summary>Checks that a number far above the latest one is taken to be from before the wrap and is shown first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AssignTimes_NumberFromBeforeTheWrap_IsShownFirst()
    {
        var timeline = new MpegVideoFileTimeline();
        timeline.Record(0, First);
        timeline.Record(Before, Second);
        var packets = Packets();
        timeline.AssignTimes(packets, CancellationToken.None);
        await Assert.That(packets[Second].Time).IsLessThan(packets[First].Time);
    }

    /// <summary>Makes the packets that the tests give times to.</summary>
    /// <returns>The packets.</returns>
    private static List<MpegVideoFilePacket> Packets() => [new(0, 0, 1, 0, Duration, true, true), new(1, 1, 1, 0, Duration, false, false), new(Second + 1, Second + 1, 1, 0, Duration, false, false)];
}
