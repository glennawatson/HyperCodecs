// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;
using HyperCodecs.Containers.Asf;

namespace HyperCodecs.Tests;

/// <summary>Checks that a seek index finds the packet at or before a time, walking back over steps that have no entry.</summary>
public sealed class AsfSeekIndexTests
{
    /// <summary>The seconds between the index's steps.</summary>
    private const double Interval = 2;

    /// <summary>The offset of the packet at the first step.</summary>
    private const long FirstOffset = 100;

    /// <summary>The offset of the packet at the third step.</summary>
    private const long ThirdOffset = 300;

    /// <summary>The offset of the packet at the last step.</summary>
    private const long LastOffset = 500;

    /// <summary>A time inside the third step.</summary>
    private const double InsideThirdStep = 4.5;

    /// <summary>A time inside the second step, which has no entry.</summary>
    private const double InsideMissingStep = 3;

    /// <summary>A time far past the last step.</summary>
    private const double PastTheEnd = 100;

    /// <summary>Checks that a time inside a step finds that step's packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OffsetAt_TimeInsideAStep_FindsThatStepsPacket()
    {
        var offsets = Offsets(FirstOffset, -1, ThirdOffset, -1, LastOffset);
        try
        {
            await Assert.That(new AsfSeekIndex(offsets, Interval).OffsetAt(InsideThirdStep)).IsEqualTo(ThirdOffset);
        }
        finally
        {
            offsets.Return();
        }
    }

    /// <summary>Checks that a step with no entry takes the nearest earlier step's packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OffsetAt_StepWithoutAnEntry_WalksBackToAnEarlierStep()
    {
        var offsets = Offsets(FirstOffset, -1, ThirdOffset);
        try
        {
            await Assert.That(new AsfSeekIndex(offsets, Interval).OffsetAt(InsideMissingStep)).IsEqualTo(FirstOffset);
        }
        finally
        {
            offsets.Return();
        }
    }

    /// <summary>Checks that a time past the last step takes the last step's packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OffsetAt_TimePastTheLastStep_TakesTheLastPacket()
    {
        var offsets = Offsets(FirstOffset, ThirdOffset, LastOffset);
        try
        {
            await Assert.That(new AsfSeekIndex(offsets, Interval).OffsetAt(PastTheEnd)).IsEqualTo(LastOffset);
        }
        finally
        {
            offsets.Return();
        }
    }

    /// <summary>Checks that when no step at or before the time has an entry, the start of the data is used, and so for an empty index and a negative time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OffsetAt_NoEntryAtOrBefore_IsZero()
    {
        var missing = Offsets(-1, -1, ThirdOffset);
        var empty = Offsets();
        try
        {
            await Assert.That(new AsfSeekIndex(missing, Interval).OffsetAt(InsideMissingStep)).IsEqualTo(0);
            await Assert.That(new AsfSeekIndex(empty, Interval).OffsetAt(InsideMissingStep)).IsEqualTo(0);
            await Assert.That(new AsfSeekIndex(missing, Interval).OffsetAt(-InsideMissingStep)).IsEqualTo(0);
        }
        finally
        {
            missing.Return();
            empty.Return();
        }
    }

    /// <summary>Builds a pooled list of offsets.</summary>
    /// <param name="values">The offsets.</param>
    /// <returns>The list.</returns>
    private static ContainerPooledList<long> Offsets(params long[] values)
    {
        var list = new ContainerPooledList<long>();
        foreach (var value in values)
        {
            list.Add(value);
        }

        return list;
    }
}
