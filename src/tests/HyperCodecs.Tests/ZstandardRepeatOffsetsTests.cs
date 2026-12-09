// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks how offset values map to the history of the last three match offsets, as RFC 8878 section 3.1.1.5 defines.</summary>
public sealed class ZstandardRepeatOffsetsTests
{
    /// <summary>The first offset in a new frame.</summary>
    private const uint InitialFirst = 1;

    /// <summary>The second offset in a new frame.</summary>
    private const uint InitialSecond = 4;

    /// <summary>The third offset in a new frame.</summary>
    private const uint InitialThird = 8;

    /// <summary>The code for the second most recent offset.</summary>
    private const uint SecondRepeatCode = 2;

    /// <summary>The number of codes that stand for a repeated offset.</summary>
    private const uint RepeatCodes = 3;

    /// <summary>Resolves each repeat code, with and without literals before the match, from a new frame's history.</summary>
    /// <param name="offsetValue">The offset value read from the sequence.</param>
    /// <param name="literalLength">The number of literals before the match.</param>
    /// <param name="expected">The distance the value stands for.</param>
    /// <returns>A task that completes after checking the distance.</returns>
    [Test]
    [Arguments(1U, 5, InitialFirst)]
    [Arguments(2U, 5, InitialSecond)]
    [Arguments(3U, 5, InitialThird)]
    [Arguments(1U, 0, InitialSecond)]
    [Arguments(2U, 0, InitialThird)]
    [Arguments(3U, 0, InitialFirst - 1)]
    public async Task Resolve_RepeatCode_ReturnsTheRemembered(uint offsetValue, int literalLength, uint expected)
    {
        var offsets = ZstandardRepeatOffsets.ForFrame();

        var distance = offsets.Resolve(offsetValue, literalLength);

        await Assert.That(distance).IsEqualTo(expected);
    }

    /// <summary>Resolves a new offset and then finds it again as the most recent.</summary>
    /// <returns>A task that completes after checking the distances.</returns>
    [Test]
    public async Task Resolve_NewOffset_BecomesTheMostRecent()
    {
        const uint Distance = 100;
        var offsets = ZstandardRepeatOffsets.ForFrame();

        var first = offsets.Resolve(Distance + RepeatCodes, 1);
        var repeated = offsets.Resolve(1, 1);
        var shifted = offsets.Resolve(SecondRepeatCode, 1);

        await Assert.That(first).IsEqualTo(Distance);
        await Assert.That(repeated).IsEqualTo(Distance);
        await Assert.That(shifted).IsEqualTo(InitialFirst);
    }
}
