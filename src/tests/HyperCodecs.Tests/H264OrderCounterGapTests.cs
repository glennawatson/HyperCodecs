// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks the picture order counts that the full engine makes up for frames that are missing from a run of frame numbers.</summary>
public sealed class H264OrderCounterGapTests
{
    /// <summary>The picture order count type that follows the frame number.</summary>
    private const int FrameNumberOrder = 2;

    /// <summary>The first frame number of the gap, near the top of the range.</summary>
    private const int Late = 14;

    /// <summary>The frame number after the wrap.</summary>
    private const int Early = 1;

    /// <summary>Checks that a made-up frame whose frame number is lower than the one before it is counted as after the wrap.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ComputeMissing_AfterTheFrameNumberWraps_AddsTheRange()
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet { OrderType = FrameNumberOrder }.BuildPayload());
        var counter = new H264FullOrderCounter();
        counter.ComputeMissing(Late, sequenceParameterSet, out var before, out _);
        counter.ComputeMissing(Early, sequenceParameterSet, out var after, out _);
        await Assert.That(after).IsGreaterThan(before);
    }

    /// <summary>Checks that a made-up frame of a stream that codes the order count in each slice has the count 0.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ComputeMissing_WithTheCountInTheSlices_IsZero()
    {
        var sequenceParameterSet = H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet().BuildPayload());
        new H264FullOrderCounter().ComputeMissing(Late, sequenceParameterSet, out var top, out var bottom);
        await Assert.That(top).IsEqualTo(0);
        await Assert.That(bottom).IsEqualTo(0);
    }
}
