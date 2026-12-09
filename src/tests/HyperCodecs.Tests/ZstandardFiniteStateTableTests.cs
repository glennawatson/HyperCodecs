// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks the probability descriptions that start Zstandard finite-state tables.</summary>
public sealed class ZstandardFiniteStateTableTests
{
    /// <summary>The accuracy that gives a table of 32 states.</summary>
    private const int SmallAccuracy = 5;

    /// <summary>The number of states at the small accuracy.</summary>
    private const int SmallStates = 1 << SmallAccuracy;

    /// <summary>The largest accuracy a check allows.</summary>
    private const int AccuracyLimit = 6;

    /// <summary>The largest table the helper makes room for.</summary>
    private const int TableSize = 512;

    /// <summary>The number of symbols a short alphabet holds.</summary>
    private const int ShortAlphabet = 4;

    /// <summary>The number of symbols a table of the largest kind holds.</summary>
    private const int LargeAlphabet = 36;

    /// <summary>The probability of each of two equal symbols in a table of 32 states.</summary>
    private const short Half = 16;

    /// <summary>The probability of each of four equal symbols in a table of 32 states.</summary>
    private const short Eighth = 8;

    /// <summary>The probability of a rare symbol.</summary>
    private const short Rare = -1;

    /// <summary>The probability of the common symbol next to rare ones.</summary>
    private const short Common = 30;

    /// <summary>The number of omitted symbols between the common and the rare symbol.</summary>
    private const int OmittedBeforeRare = 5;

    /// <summary>The bits of the accuracy field.</summary>
    private const int AccuracyBits = 4;

    /// <summary>The bits of a run of omitted symbols.</summary>
    private const int RunBits = 2;

    /// <summary>The run value that says another run follows.</summary>
    private const int LongRun = 3;

    /// <summary>Reads a description of two equal symbols and checks the table it makes.</summary>
    /// <returns>A task that completes after checking the table.</returns>
    [Test]
    public async Task ReadDescription_TwoEqualSymbols_FillsAHalfAndHalfTable()
    {
        var description = ZstandardDescriptionWriter.Write(SmallAccuracy, [Half, Half]);
        var table = new ZstandardFiniteStateEntry[TableSize];

        var consumed = ZstandardFiniteStateTable.ReadDescription(description, LargeAlphabet, AccuracyLimit, table, out var accuracy);

        await Assert.That(consumed).IsEqualTo(description.Length);
        await Assert.That(accuracy).IsEqualTo(SmallAccuracy);
        await Assert.That(table[..SmallStates].Count(static entry => entry.Symbol == 0)).IsEqualTo(Half);
        await Assert.That(table[..SmallStates].Count(static entry => entry.Symbol == 1)).IsEqualTo(Half);
    }

    /// <summary>Reads a description with omitted symbols and a rare symbol.</summary>
    /// <returns>A task that completes after checking the table.</returns>
    [Test]
    public async Task ReadDescription_OmittedAndRareSymbols_FillsTheTable()
    {
        var description = ZstandardDescriptionWriter.Write(SmallAccuracy, [Common, 0, 0, 0, 0, 0, Rare, 1]);
        var table = new ZstandardFiniteStateEntry[TableSize];

        _ = ZstandardFiniteStateTable.ReadDescription(description, LargeAlphabet, AccuracyLimit, table, out var accuracy);

        await Assert.That(accuracy).IsEqualTo(SmallAccuracy);
        await Assert.That(table[..SmallStates].Count(static entry => entry.Symbol == 0)).IsEqualTo(Common);
        await Assert.That(table[..SmallStates].Count(static entry => entry.Symbol == OmittedBeforeRare + 1)).IsEqualTo(1);
    }

    /// <summary>Rejects a table whose accuracy is above the limit for its alphabet.</summary>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task ReadDescription_AccuracyAboveTheLimit_ThrowsInvalidData()
    {
        var description = ZstandardDescriptionWriter.Write(AccuracyLimit, [SmallStates, SmallStates]);

        await Assert.That(() => Read(description, LargeAlphabet, SmallAccuracy)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects descriptions that do not add up to the full probability, that name too few symbols, or that end too soon.</summary>
    /// <param name="shape">Which kind of bad description to build.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(DescriptionFault.TooLittleProbability)]
    [Arguments(DescriptionFault.OneSymbol)]
    [Arguments(DescriptionFault.Truncated)]
    [Arguments(DescriptionFault.ZeroRunPastTheAlphabet)]
    public async Task ReadDescription_BadDescription_ThrowsInvalidData(DescriptionFault shape) =>
        await Assert.That(() => Read(BadDescription(shape), ShortAlphabet, AccuracyLimit)).Throws<InvalidDataException>();

    /// <summary>Builds a description with one fault.</summary>
    /// <param name="shape">The fault.</param>
    /// <returns>The description bytes.</returns>
    private static byte[] BadDescription(DescriptionFault shape) => shape switch
    {
        DescriptionFault.TooLittleProbability => ZstandardDescriptionWriter.Write(SmallAccuracy, [Eighth, Eighth, Eighth, Eighth - 1]),
        DescriptionFault.OneSymbol => ZstandardDescriptionWriter.Write(SmallAccuracy, [SmallStates]),
        DescriptionFault.Truncated => [0x00],
        _ => new LeastSignificantBitWriter().Bits(0, AccuracyBits).Bits(1, SmallAccuracy).Bits(LongRun, RunBits).Bits(LongRun, RunBits).Bits(LongRun, RunBits).ToArray(),
    };

    /// <summary>Reads a description and discards the table.</summary>
    /// <param name="description">The description bytes.</param>
    /// <param name="alphabet">The number of symbols allowed.</param>
    /// <param name="limit">The largest accuracy allowed.</param>
    private static void Read(byte[] description, int alphabet, int limit)
    {
        var table = new ZstandardFiniteStateEntry[TableSize];
        _ = ZstandardFiniteStateTable.ReadDescription(description, alphabet, limit, table, out _);
    }
}
