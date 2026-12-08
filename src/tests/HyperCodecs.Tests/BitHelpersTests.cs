// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Tests;

/// <summary>Tests the small helpers that work out how many bits a count of values needs.</summary>
public sealed class BitHelpersTests
{
    /// <summary>Checks the bits needed to code each value of a count.</summary>
    /// <param name="count">The number of values.</param>
    /// <param name="expected">The bits.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(1, 0)]
    [Arguments(2, 1)]
    [Arguments(3, 2)]
    [Arguments(4, 2)]
    [Arguments(5, 3)]
    [Arguments(256, 8)]
    [Arguments(257, 9)]
    public async Task CeilLog2_Count_GivesTheBitsThatCodeEveryValue(int count, int expected) => await Assert.That(BitHelpers.CeilLog2(count)).IsEqualTo(expected);
}
