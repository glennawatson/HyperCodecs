// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the truncation rules of the backward high throughput bit reader.</summary>
public sealed class Jpeg2000HighThroughputBackwardBitsTests
{
    /// <summary>The number of bits that exceeds the first nibble.</summary>
    private const int TooManyBits = 5;

    /// <summary>Rejects a variable length codeword that is longer than the real bits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Advance_CodewordLongerThanStoredBits_Throws() =>
        await Assert.That(AdvancePastStored).Throws<InvalidDataException>();

    /// <summary>Allows a refinement codeword to run past the real bits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Advance_RefinementBeyondStoredBits_ReadsZero() =>
        await Assert.That(ReadRefinement()).IsEqualTo(0U);

    /// <summary>Advances a variable length reader past its stored bits.</summary>
    private static void AdvancePastStored()
    {
        var bits = new Jpeg2000HighThroughputBackwardBits([0, 0], false);
        bits.Advance(TooManyBits);
    }

    /// <summary>Reads from an empty refinement segment.</summary>
    /// <returns>The value read.</returns>
    private static uint ReadRefinement()
    {
        var bits = new Jpeg2000HighThroughputBackwardBits([], true);
        return bits.Read(TooManyBits);
    }
}
