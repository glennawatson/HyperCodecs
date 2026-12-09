// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks which locations next to a macroblock have not been decoded yet.</summary>
public sealed class H264NeighbourLocationTests
{
    /// <summary>The width and height of a macroblock of luma.</summary>
    private const int Size = 16;

    /// <summary>Checks that only locations below the macroblock, and to its right on rows that are not above it, are not decoded yet.</summary>
    /// <param name="x">The column relative to the macroblock.</param>
    /// <param name="y">The row relative to the macroblock.</param>
    /// <param name="expected">Whether the location is not decoded yet.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, Size, true)]
    [Arguments(0, 0, false)]
    [Arguments(Size, 0, true)]
    [Arguments(Size, -1, false)]
    [Arguments(-1, -1, false)]
    [Arguments(0, -1, false)]
    public async Task IsNotYetDecoded_IsTrueBelowAndToTheRight(int x, int y, bool expected) =>
        await Assert.That(H264FullNeighbours.IsNotYetDecoded(x, y, Size, Size)).IsEqualTo(expected);
}
