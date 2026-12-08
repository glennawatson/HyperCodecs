// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks Huffman table construction, selection and coding limits.</summary>
public sealed class Jbig2HuffmanTableErrorTests
{
    /// <summary>The first selector that the standard tables of a field do not offer.</summary>
    private const int ReservedSelector = 4;

    /// <summary>A suffix width beyond the 32 bits that Annex B allows.</summary>
    private const byte TooWide = 33;

    /// <summary>The longest suffix that Annex B allows.</summary>
    private const byte FullWidth = 32;

    /// <summary>The bits of a zero prefix followed by thirty-two one bits.</summary>
    private static readonly byte[] ZeroThenOnes = [0x7F, 0xFF, 0xFF, 0xFF, 0x80];

    /// <summary>The lines of a table with one range line and an out-of-band line.</summary>
    private static readonly HuffmanLine[] OutOfBandLines = [new(1, 0, 0), new(1, 0, 0, HuffmanLineKind.OutOfBand)];

    /// <summary>Rejects a suffix wider than 32 bits.</summary>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>A task that completes after the table is rejected.</returns>
    [Test]
    public async Task Create_SuffixWiderThanThirtyTwoBits_ThrowsInvalidData(CancellationToken cancellationToken) =>
        await Assert.That(() => HuffmanTable.Create([new(1, TooWide, 0)], cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("32 bits");

    /// <summary>Rejects an out-of-band code where a value is required.</summary>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>A task that completes after the code is rejected.</returns>
    [Test]
    public async Task ReadRequired_OutOfBandCode_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var table = HuffmanTable.Create(OutOfBandLines, cancellationToken);
        await Assert.That(() => ReadAll(table, [0x80])).Throws<InvalidDataException>().WithMessageContaining("out of band");
    }

    /// <summary>Rejects a lower-range suffix that leaves the signed range.</summary>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>A task that completes after the value is rejected.</returns>
    [Test]
    public async Task Read_LowerRangeBelowSignedRange_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var table = HuffmanTable.Create([new(1, FullWidth, int.MinValue, HuffmanLineKind.LowerRange)], cancellationToken);
        await Assert.That(() => ReadAll(table, ZeroThenOnes)).Throws<InvalidDataException>().WithMessageContaining("signed range");
    }

    /// <summary>Rejects values that a standard table cannot code.</summary>
    /// <param name="value">The value, where null is out of band.</param>
    /// <returns>A task that completes after the value is rejected.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(null)]
    public async Task WriteStandard_UncodableValue_ThrowsArgumentOutOfRange(int? value) =>
        await Assert.That(() => Write(value)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Rejects selectors that name no table, a missing custom table, or a table with the wrong out-of-band support.</summary>
    /// <param name="selector">The selector.</param>
    /// <returns>A task that completes after the selection is rejected.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(HuffmanTableSelection.Custom)]
    [Arguments(ReservedSelector)]
    public async Task Select_UnavailableTable_ThrowsInvalidData(int selector) =>
        await Assert.That(() => Select(selector)).Throws<InvalidDataException>();

    /// <summary>Selects the first standard table.</summary>
    /// <returns>A task that completes after the selection is made.</returns>
    [Test]
    public async Task Select_FirstStandardTable_ReturnsIt()
    {
        var selected = new HuffmanTableSelection([]).Select(0, StandardHuffmanTables.TableB1, null, null, false);
        await Assert.That(selected.HasOutOfBand).IsEqualTo(StandardHuffmanTables.TableB1.HasOutOfBand);
    }

    /// <summary>Reads one required value from the bytes.</summary>
    /// <param name="table">The table.</param>
    /// <param name="bytes">The coded bits.</param>
    /// <returns>The value.</returns>
    private static int ReadAll(in HuffmanTable table, byte[] bytes)
    {
        var reader = new MostSignificantBitReader(bytes);
        return table.ReadRequired(ref reader);
    }

    /// <summary>Writes a value with the first standard table.</summary>
    /// <param name="value">The value, where null is out of band.</param>
    private static void Write(int? value)
    {
        Span<byte> scratch = stackalloc byte[Jbig2HuffmanWriter.ScratchLength];
        var writer = new Jbig2HuffmanWriter(scratch);
        try
        {
            StandardHuffmanTables.TableB1.WriteStandard(ref writer, value);
        }
        finally
        {
            writer.Release();
        }
    }

    /// <summary>Selects from the first, second or custom position of a selection with no custom tables and no second or third standard table.</summary>
    /// <param name="selector">The selector.</param>
    /// <returns>The selected table.</returns>
    private static HuffmanTable Select(int selector) => new HuffmanTableSelection([]).Select(selector, StandardHuffmanTables.TableB1, null, null, false);
}
