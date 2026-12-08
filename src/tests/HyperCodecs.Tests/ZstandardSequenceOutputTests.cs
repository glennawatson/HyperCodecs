// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks that a sequence copies its literals and match, and that it is refused when it reaches outside what it may touch.</summary>
public sealed class ZstandardSequenceOutputTests
{
    /// <summary>The number of history bytes before the sequence.</summary>
    private const int HistoryLength = 8;

    /// <summary>The size of the output buffer.</summary>
    private const int OutputLength = 64;

    /// <summary>The number of repeat codes, which a distance is offset by.</summary>
    private const uint RepeatCodes = 3;

    /// <summary>The number of literals in the sequence.</summary>
    private const int LiteralCount = 2;

    /// <summary>The length of the match in the sequence.</summary>
    private const int MatchLength = 3;

    /// <summary>The offset value that stands for a distance of two bytes.</summary>
    private const uint DistanceTwoValue = 5;

    /// <summary>The offset value that stands for a distance of four bytes.</summary>
    private const uint DistanceFourValue = 7;

    /// <summary>The offset value that repeats the last offset less one, which is zero in a new frame.</summary>
    private const uint RepeatMinusOneValue = 3;

    /// <summary>The offset value of a distance beyond the history.</summary>
    private const uint FarOffsetValue = 100;

    /// <summary>The window that is too narrow for a distance of four bytes.</summary>
    private const ulong NarrowWindow = 3;

    /// <summary>The window every check allows.</summary>
    private const ulong WideWindow = 1_000;

    /// <summary>Restores a sequence of two literals and a three byte match.</summary>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Restore_LiteralsAndMatch_WritesBoth()
    {
        const uint Distance = 2;
        var output = new byte[OutputLength];
        "history!"u8.CopyTo(output);

        var position = Restore(output, new(LiteralCount, MatchLength, Distance + RepeatCodes), "xy"u8.ToArray(), OutputLength, WideWindow);

        await Assert.That(position).IsEqualTo(HistoryLength + LiteralCount + MatchLength);
        await Assert.That(output.AsSpan(HistoryLength, LiteralCount + MatchLength).SequenceEqual("xyxyx"u8)).IsTrue();
    }

    /// <summary>Refuses sequences that reach outside the block, the literals, or the history.</summary>
    /// <param name="literalLength">The literals the sequence claims.</param>
    /// <param name="matchLength">The match length.</param>
    /// <param name="offsetValue">The offset value.</param>
    /// <param name="end">The end of the block.</param>
    /// <param name="window">The window.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(LiteralCount, MatchLength, DistanceTwoValue, HistoryLength + LiteralCount + MatchLength - 1, WideWindow)]
    [Arguments(LiteralCount + 1, MatchLength, DistanceTwoValue, OutputLength, WideWindow)]
    [Arguments(0, MatchLength, RepeatMinusOneValue, OutputLength, WideWindow)]
    [Arguments(LiteralCount, MatchLength, FarOffsetValue, OutputLength, WideWindow)]
    [Arguments(LiteralCount, MatchLength, DistanceFourValue, OutputLength, NarrowWindow)]
    public async Task Restore_OutsideTheLimits_ThrowsInvalidData(int literalLength, int matchLength, uint offsetValue, int end, ulong window)
    {
        var output = new byte[OutputLength];

        await Assert.That(() => Restore(output, new(literalLength, matchLength, offsetValue), "xy"u8.ToArray(), end, window)).Throws<InvalidDataException>();
    }

    /// <summary>Restores one sequence after the history.</summary>
    /// <param name="output">The output with its history.</param>
    /// <param name="sequence">The sequence.</param>
    /// <param name="literals">The literal bytes.</param>
    /// <param name="end">The end of the block.</param>
    /// <param name="window">The window.</param>
    /// <returns>The position after the sequence.</returns>
    private static int Restore(byte[] output, ZstandardSequence sequence, byte[] literals, int end, ulong window)
    {
        var offsets = ZstandardRepeatOffsets.ForFrame();
        var position = HistoryLength;
        ZstandardSequenceOutput.Restore(sequence, ref offsets, literals, output, new(HistoryLength, end, window), ref position);
        return position;
    }
}
