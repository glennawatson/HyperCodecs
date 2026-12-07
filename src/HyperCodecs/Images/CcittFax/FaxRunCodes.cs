// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Decodes the run-length tables in T.4 and T.6.</summary>
internal static class FaxRunCodes
{
    /// <summary>The result when a one-dimensional line enters uncompressed mode.</summary>
    internal const int Literal = -1;

    /// <summary>The smallest length represented by a make-up code.</summary>
    internal const int MakeupUnit = 64;

    /// <summary>The largest length represented by a single make-up code.</summary>
    internal const int MaximumMakeup = 2560;

    /// <summary>The longest run code in T.4 or T.6.</summary>
    private const int LookupWidth = 13;

    /// <summary>The first length represented by the common make-up codes.</summary>
    private const int CommonMakeupStart = 1792;

    /// <summary>A value outside the run table that identifies uncompressed mode.</summary>
    private const int LiteralValue = 2561;

    /// <summary>The white prefixes, indexed by the next 13 input bits.</summary>
    private static readonly ushort[] WhiteLookup = CreateLookup(WhiteTerminating, WhiteMakeup);

    /// <summary>The black prefixes, indexed by the next 13 input bits.</summary>
    private static readonly ushort[] BlackLookup = CreateLookup(BlackTerminating, BlackMakeup);

    /// <summary>Gets the white terminating codes for run lengths 0 through 63, with a leading length marker.</summary>
    private static ReadOnlySpan<ushort> WhiteTerminating =>
    [
        0b1_0011_0101, 0b100_0111, 0b1_0111, 0b1_1000, 0b1_1011, 0b1_1100, 0b1_1110, 0b1_1111,
        0b11_0011, 0b11_0100, 0b10_0111, 0b10_1000, 0b100_1000, 0b100_0011, 0b111_0100, 0b111_0101,
        0b110_1010, 0b110_1011, 0b1010_0111, 0b1000_1100, 0b1000_1000, 0b1001_0111, 0b1000_0011, 0b1000_0100,
        0b1010_1000, 0b1010_1011, 0b1001_0011, 0b1010_0100, 0b1001_1000, 0b1_0000_0010, 0b1_0000_0011, 0b1_0001_1010,
        0b1_0001_1011, 0b1_0001_0010, 0b1_0001_0011, 0b1_0001_0100, 0b1_0001_0101, 0b1_0001_0110, 0b1_0001_0111, 0b1_0010_1000,
        0b1_0010_1001, 0b1_0010_1010, 0b1_0010_1011, 0b1_0010_1100, 0b1_0010_1101, 0b1_0000_0100, 0b1_0000_0101, 0b1_0000_1010,
        0b1_0000_1011, 0b1_0101_0010, 0b1_0101_0011, 0b1_0101_0100, 0b1_0101_0101, 0b1_0010_0100, 0b1_0010_0101, 0b1_0101_1000,
        0b1_0101_1001, 0b1_0101_1010, 0b1_0101_1011, 0b1_0100_1010, 0b1_0100_1011, 0b1_0011_0010, 0b1_0011_0011, 0b1_0011_0100,
    ];

    /// <summary>Gets the black terminating codes for run lengths 0 through 63, with a leading length marker.</summary>
    private static ReadOnlySpan<ushort> BlackTerminating =>
    [
        0b100_0011_0111, 0b1010, 0b111, 0b110, 0b1011, 0b1_0011, 0b1_0010, 0b10_0011,
        0b100_0101, 0b100_0100, 0b1000_0100, 0b1000_0101, 0b1000_0111, 0b1_0000_0100, 0b1_0000_0111, 0b10_0001_1000,
        0b100_0001_0111, 0b100_0001_1000, 0b100_0000_1000, 0b1000_0110_0111, 0b1000_0110_1000, 0b1000_0110_1100, 0b1000_0011_0111, 0b1000_0010_1000,
        0b1000_0001_0111, 0b1000_0001_1000, 0b1_0000_1100_1010, 0b1_0000_1100_1011, 0b1_0000_1100_1100, 0b1_0000_1100_1101, 0b1_0000_0110_1000, 0b1_0000_0110_1001,
        0b1_0000_0110_1010, 0b1_0000_0110_1011, 0b1_0000_1101_0010, 0b1_0000_1101_0011, 0b1_0000_1101_0100, 0b1_0000_1101_0101, 0b1_0000_1101_0110, 0b1_0000_1101_0111,
        0b1_0000_0110_1100, 0b1_0000_0110_1101, 0b1_0000_1101_1010, 0b1_0000_1101_1011, 0b1_0000_0101_0100, 0b1_0000_0101_0101, 0b1_0000_0101_0110, 0b1_0000_0101_0111,
        0b1_0000_0110_0100, 0b1_0000_0110_0101, 0b1_0000_0101_0010, 0b1_0000_0101_0011, 0b1_0000_0010_0100, 0b1_0000_0011_0111, 0b1_0000_0011_1000, 0b1_0000_0010_0111,
        0b1_0000_0010_1000, 0b1_0000_0101_1000, 0b1_0000_0101_1001, 0b1_0000_0010_1011, 0b1_0000_0010_1100, 0b1_0000_0101_1010, 0b1_0000_0110_0110, 0b1_0000_0110_0111,
    ];

    /// <summary>Gets the white make-up codes for lengths 64 through 1728, with a leading length marker.</summary>
    private static ReadOnlySpan<ushort> WhiteMakeup =>
    [
        0b11_1011, 0b11_0010, 0b101_0111, 0b1011_0111, 0b1_0011_0110, 0b1_0011_0111, 0b1_0110_0100,
        0b1_0110_0101, 0b1_0110_1000, 0b1_0110_0111, 0b10_1100_1100, 0b10_1100_1101, 0b10_1101_0010, 0b10_1101_0011,
        0b10_1101_0100, 0b10_1101_0101, 0b10_1101_0110, 0b10_1101_0111, 0b10_1101_1000, 0b10_1101_1001, 0b10_1101_1010,
        0b10_1101_1011, 0b10_1001_1000, 0b10_1001_1001, 0b10_1001_1010, 0b101_1000, 0b10_1001_1011,
    ];

    /// <summary>Gets the black make-up codes for lengths 64 through 1728, with a leading length marker.</summary>
    private static ReadOnlySpan<ushort> BlackMakeup =>
    [
        0b100_0000_1111, 0b1_0000_1100_1000, 0b1_0000_1100_1001, 0b1_0000_0101_1011, 0b1_0000_0011_0011, 0b1_0000_0011_0100, 0b1_0000_0011_0101,
        0b10_0000_0110_1100, 0b10_0000_0110_1101, 0b10_0000_0100_1010, 0b10_0000_0100_1011, 0b10_0000_0100_1100, 0b10_0000_0100_1101, 0b10_0000_0111_0010,
        0b10_0000_0111_0011, 0b10_0000_0111_0100, 0b10_0000_0111_0101, 0b10_0000_0111_0110, 0b10_0000_0111_0111, 0b10_0000_0101_0010, 0b10_0000_0101_0011,
        0b10_0000_0101_0100, 0b10_0000_0101_0101, 0b10_0000_0101_1010, 0b10_0000_0101_1011, 0b10_0000_0110_0100, 0b10_0000_0110_0101,
    ];

    /// <summary>Gets the make-up codes shared by both colors for lengths 1792 through 2560.</summary>
    private static ReadOnlySpan<ushort> CommonMakeup =>
    [
        0b1000_0000_1000, 0b1000_0000_1100, 0b1000_0000_1101, 0b1_0000_0001_0010, 0b1_0000_0001_0011, 0b1_0000_0001_0100, 0b1_0000_0001_0101,
        0b1_0000_0001_0110, 0b1_0000_0001_0111, 0b1_0000_0001_1100, 0b1_0000_0001_1101, 0b1_0000_0001_1110, 0b1_0000_0001_1111,
    ];

    /// <summary>Gets the terminating code for a run shorter than one make-up unit.</summary>
    /// <param name="length">The remaining length, between zero and 63 samples.</param>
    /// <param name="black">Whether the run is black.</param>
    /// <returns>The code with the leading length marker.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ushort GetTerminatingCode(int length, bool black) => (black ? BlackTerminating : WhiteTerminating)[length];

    /// <summary>Gets the make-up code for a positive multiple of one make-up unit.</summary>
    /// <param name="length">The run length, between 64 and 2560 samples.</param>
    /// <param name="black">Whether the run is black.</param>
    /// <returns>The code with the leading length marker.</returns>
    internal static ushort GetMakeupCode(int length, bool black) =>
        length >= CommonMakeupStart
            ? CommonMakeup[(length - CommonMakeupStart) / MakeupUnit]
            : (black ? BlackMakeup : WhiteMakeup)[(length / MakeupUnit) - 1];

    /// <summary>Emits a complete run as required by T.4 section 4.1.1 and T.6 section 2.2.4.</summary>
    /// <typeparam name="TWriter">The coded payload writer.</typeparam>
    /// <param name="output">The writer positioned at the start of the run.</param>
    /// <param name="length">The number of samples, including a possible zero-length run.</param>
    /// <param name="black">Whether the samples are black.</param>
    /// <param name="cancellationToken">Cancels long runs made up of repeated codes.</param>
    internal static void WriteRun<TWriter>(scoped ref FaxBitOutput<TWriter> output, int length, bool black, CancellationToken cancellationToken)
        where TWriter : System.Buffers.IBufferWriter<byte>, allows ref struct
    {
        while (length >= MakeupUnit)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var makeup = Math.Min(length - (length % MakeupUnit), MaximumMakeup);
            output.Write(GetMakeupCode(makeup, black));
            length -= makeup;
        }

        output.Write(GetTerminatingCode(length, black));
    }

    /// <summary>Reads a run length, including any make-up codes before its terminator.</summary>
    /// <param name="bits">The reader at the run code.</param>
    /// <param name="black">Uses the black run table instead of the white table.</param>
    /// <param name="remaining">The remaining samples in this scan line.</param>
    /// <param name="allowLiteral">Whether an uncompressed-mode marker can replace the run.</param>
    /// <param name="run">Receives the run length or the uncompressed-mode marker.</param>
    /// <returns>The outcome of reading the run.</returns>
    internal static FaxReadError TryReadRun(ref FaxBits bits, bool black, int remaining, bool allowLiteral, out int run)
    {
        var table = black ? BlackLookup : WhiteLookup;
        run = 0;
        while (true)
        {
            bits.CancellationToken.ThrowIfCancellationRequested();
            var entry = table[bits.Peek(LookupWidth)];
            if (entry == 0)
            {
                return FaxReadError.InvalidRun;
            }

            if (!bits.TrySkip(FaxPrefixLookup.GetWidth(entry)))
            {
                return FaxReadError.EndOfInput;
            }

            var length = FaxPrefixLookup.GetValue(entry);
            if (length == LiteralValue)
            {
                return ReadLiteral(allowLiteral, ref run);
            }

            if (length > remaining - run)
            {
                return FaxReadError.RunTooLong;
            }

            run += length;
            if (length < MakeupUnit)
            {
                return FaxReadError.None;
            }
        }
    }

    /// <summary>Accepts an uncompressed escape only at the start of a run that permits it.</summary>
    /// <param name="allowed">Whether uncompressed coding is permitted at this position.</param>
    /// <param name="run">The accumulated run length, updated to the escape marker.</param>
    /// <returns>The result of checking the escape.</returns>
    private static FaxReadError ReadLiteral(bool allowed, ref int run)
    {
        var valid = allowed && run == 0;
        run = Literal;
        return valid ? FaxReadError.None : FaxReadError.RunTooLong;
    }

    /// <summary>Expands prefix codes so a run symbol requires one lookup.</summary>
    /// <param name="terminating">The terminating codes for one color.</param>
    /// <param name="makeup">The make-up codes for that color.</param>
    /// <returns>The decode table for the color.</returns>
    private static ushort[] CreateLookup(ReadOnlySpan<ushort> terminating, ReadOnlySpan<ushort> makeup)
    {
        var table = new ushort[1 << LookupWidth];
        for (var length = 0; length < terminating.Length; length++)
        {
            FaxPrefixLookup.Add(table, terminating[length], length);
        }

        for (var index = 0; index < makeup.Length; index++)
        {
            FaxPrefixLookup.Add(table, makeup[index], (index + 1) * MakeupUnit);
        }

        for (var index = 0; index < CommonMakeup.Length; index++)
        {
            FaxPrefixLookup.Add(table, CommonMakeup[index], CommonMakeupStart + (index * MakeupUnit));
        }

        FaxPrefixLookup.Add(table, 0b1_0000_0000_1111, LiteralValue);
        return table;
    }
}
