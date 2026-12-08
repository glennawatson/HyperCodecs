// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks the four ways a sequence section picks a table, and the section header that picks them.</summary>
public sealed class ZstandardSequenceTableTests
{
    /// <summary>The mode that uses the predefined distribution.</summary>
    private const int PredefinedMode = 0;

    /// <summary>The mode that stores one symbol.</summary>
    private const int RunLengthMode = 1;

    /// <summary>The mode that describes a new distribution.</summary>
    private const int CompressedMode = 2;

    /// <summary>The mode that keeps the last table.</summary>
    private const int RepeatMode = 3;

    /// <summary>The accuracy of the description in the compressed mode check.</summary>
    private const int DescribedAccuracy = 5;

    /// <summary>The probability of each of the two symbols in that description.</summary>
    private const short HalfProbability = 16;

    /// <summary>The number of states a table of that accuracy has.</summary>
    private const int DescribedStates = 1 << DescribedAccuracy;

    /// <summary>The number of table symbol bytes in the sequence header check.</summary>
    private const int SymbolBytes = 3;

    /// <summary>The offset code stored in the run-length check.</summary>
    private const byte StoredSymbol = 7;

    /// <summary>Applies the predefined mode, which reads nothing.</summary>
    /// <returns>A task that completes after checking the table.</returns>
    [Test]
    public async Task Read_PredefinedMode_ConsumesNothingAndKeepsThePredefinedAccuracy()
    {
        var (consumed, accuracy) = ReadTable([PredefinedMode], [])[^1];

        await Assert.That(consumed).IsEqualTo(0);
        await Assert.That(accuracy).IsEqualTo(ZstandardSequenceCodes.PredefinedOffsetAccuracy);
    }

    /// <summary>Applies the run-length mode, which reads one symbol.</summary>
    /// <returns>A task that completes after checking the table.</returns>
    [Test]
    public async Task Read_RunLengthMode_ConsumesOneByteAndHasNoStateBits()
    {
        var (consumed, accuracy) = ReadTable([RunLengthMode], [StoredSymbol])[^1];

        await Assert.That(consumed).IsEqualTo(1);
        await Assert.That(accuracy).IsEqualTo(0);
    }

    /// <summary>Applies the compressed mode, which reads a description.</summary>
    /// <returns>A task that completes after checking the table.</returns>
    [Test]
    public async Task Read_CompressedMode_ConsumesTheDescription()
    {
        var description = ZstandardDescriptionWriter.Write(DescribedAccuracy, [HalfProbability, HalfProbability]);

        var (consumed, accuracy) = ReadTable([CompressedMode], description)[^1];

        await Assert.That(consumed).IsEqualTo(description.Length);
        await Assert.That(accuracy).IsEqualTo(DescribedAccuracy);
    }

    /// <summary>Keeps a table from an earlier mode when the repeat mode follows it.</summary>
    /// <returns>A task that completes after checking the table.</returns>
    [Test]
    public async Task Read_RepeatModeAfterAnotherMode_KeepsTheTable()
    {
        var (consumed, accuracy) = ReadTable([PredefinedMode, RepeatMode], [])[^1];

        await Assert.That(consumed).IsEqualTo(0);
        await Assert.That(accuracy).IsEqualTo(ZstandardSequenceCodes.PredefinedOffsetAccuracy);
    }

    /// <summary>Rejects a table mode that cannot be applied.</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="source">The bytes after the mode.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(RepeatMode, new byte[0])]
    [Arguments(RunLengthMode, new byte[0])]
    [Arguments(RunLengthMode, new byte[] { ZstandardSequenceCodes.OffsetSymbolCount })]
    public async Task Read_ModeWithoutATable_ThrowsInvalidData(int mode, byte[] source) =>
        await Assert.That(() => ReadTable([mode], source)).Throws<InvalidDataException>();

    /// <summary>Rejects a sequence header with no modes byte or with reserved bits set.</summary>
    /// <param name="source">The header bytes.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(new byte[0])]
    [Arguments(new byte[] { 0x01 })]
    public async Task ReadHeader_InvalidModesByte_ThrowsInvalidData(byte[] source) =>
        await Assert.That(() => ReadHeader(source)).Throws<InvalidDataException>();

    /// <summary>Reads the three run-length tables of a sequence header.</summary>
    /// <returns>A task that completes after checking the length.</returns>
    [Test]
    public async Task ReadHeader_RunLengthTables_ConsumesTheModesAndThreeSymbols()
    {
        var consumed = ReadHeader([ZstandardTestFrames.RunLengthModes, 0x00, 0x00, 0x00]);

        await Assert.That(consumed).IsEqualTo(1 + SymbolBytes);
    }

    /// <summary>Applies each mode in turn to the offset table.</summary>
    /// <param name="modes">The modes to apply, in order.</param>
    /// <param name="source">The bytes the modes read from.</param>
    /// <returns>The bytes consumed and the accuracy after each mode.</returns>
    private static ModeResult[] ReadTable(int[] modes, byte[] source)
    {
        var entries = new ZstandardFiniteStateEntry[ZstandardSequenceTables.TotalEntries];
        var table = new ZstandardSequenceTable(entries);
        var results = new List<ModeResult>();
        foreach (var mode in modes)
        {
            var alphabet = new ZstandardSequenceAlphabet(
                ZstandardSequenceCodes.OffsetSymbolCount,
                ZstandardSequenceCodes.OffsetAccuracy,
                ZstandardSequenceCodes.PredefinedOffsetAccuracy,
                ZstandardSequenceCodes.DefaultOffsets);
            results.Add(new(table.Read(mode, alphabet, source), table.Accuracy));
        }

        return [.. results];
    }

    /// <summary>Reads a sequence header with fresh tables.</summary>
    /// <param name="source">The header bytes.</param>
    /// <returns>The bytes consumed.</returns>
    private static int ReadHeader(byte[] source)
    {
        var entries = new ZstandardFiniteStateEntry[ZstandardSequenceTables.TotalEntries];
        var tables = new ZstandardSequenceTables(entries);
        return tables.ReadHeader(source);
    }

    /// <summary>The result of applying one table mode.</summary>
    /// <param name="Consumed">The bytes the mode read.</param>
    /// <param name="Accuracy">The accuracy of the table afterwards.</param>
    private readonly record struct ModeResult(int Consumed, int Accuracy);
}
