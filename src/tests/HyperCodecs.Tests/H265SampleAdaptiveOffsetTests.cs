// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks which neighbours the sample adaptive offset may use and when its vector loop may read.</summary>
public sealed class H265SampleAdaptiveOffsetTests
{
    /// <summary>The samples in a test vector.</summary>
    private const int Lanes = 8;

    /// <summary>The length of the test plane.</summary>
    private const int Length = 100;

    /// <summary>The samples in the test run.</summary>
    private const int Count = 16;

    /// <summary>The distance to the neighbour above.</summary>
    private const int Above = 32;

    /// <summary>Checks which neighbouring blocks may be used.</summary>
    /// <param name="sameSlice">Whether they are in the same slice.</param>
    /// <param name="earlierAllows">Whether the slice of the block that comes first lets the filters cross its edge.</param>
    /// <param name="laterAllows">Whether the slice of the block that comes second lets the filters cross its edge.</param>
    /// <param name="neighbourIsEarlier">Whether the neighbour comes first.</param>
    /// <param name="expected">Whether the neighbour may be used, which only the slice that comes second decides.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false, false, true, true)]
    [Arguments(false, true, false, true, false)]
    [Arguments(false, true, false, false, false)]
    [Arguments(false, false, true, false, true)]
    [Arguments(false, false, true, true, true)]
    public async Task CanCrossBetween_FollowsSliceSettings(bool sameSlice, bool earlierAllows, bool laterAllows, bool neighbourIsEarlier, bool expected)
    {
        var header = new H265SliceHeader { Deblocking = new(false, 0, 0, neighbourIsEarlier ? laterAllows : earlierAllows) };
        var other = new H265SliceHeader { Deblocking = new(false, 0, 0, neighbourIsEarlier ? earlierAllows : laterAllows) };
        await Assert.That(H265SampleAdaptiveOffset.CanCrossBetween(header, other, sameSlice, neighbourIsEarlier, true, true)).IsEqualTo(expected);
    }

    /// <summary>Checks that blocks in different tiles may be used only when the filters cross tile edges.</summary>
    /// <param name="acrossTiles">Whether the filters may cross tile edges.</param>
    /// <param name="sameTile">Whether the blocks are in the same tile.</param>
    /// <param name="expected">Whether the neighbour may be used.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, false, true)]
    [Arguments(false, true, true)]
    public async Task CanCrossBetween_FollowsTileSettings(bool acrossTiles, bool sameTile, bool expected)
    {
        var header = new H265SliceHeader { Deblocking = new(false, 0, 0, true) };
        await Assert.That(H265SampleAdaptiveOffset.CanCrossBetween(header, header, true, true, acrossTiles, sameTile)).IsEqualTo(expected);
    }

    /// <summary>Checks that a block that was not decoded can be neither the block nor the neighbour.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CanCrossBetween_MissingHeader_IsFalse()
    {
        var header = new H265SliceHeader { Deblocking = new(false, 0, 0, true) };
        await Assert.That(H265SampleAdaptiveOffset.CanCrossBetween(header, null, true, true, true, true)).IsFalse();
        await Assert.That(H265SampleAdaptiveOffset.CanCrossBetween(null, header, true, true, true, true)).IsFalse();
    }

    /// <summary>Checks the bounds the vector loop needs.</summary>
    /// <param name="start">The first sample.</param>
    /// <param name="first">The first step.</param>
    /// <param name="second">The second step.</param>
    /// <param name="expected">Whether every read is inside the plane.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Above, -Above, Above, true)]
    [Arguments(Above, -Above - 1, Above, false)]
    [Arguments(Above, -Above, -Above - 1, false)]
    [Arguments(Above, Length, 0, false)]
    [Arguments(Above, 0, Length, false)]
    public async Task IsReadable_ChecksBothNeighboursAndTheEnd(int start, int first, int second, bool expected) =>
        await Assert.That(H265SampleAdaptiveOffset.IsReadable(start, Count, new(first, second), Lanes, Length)).IsEqualTo(expected);
}
