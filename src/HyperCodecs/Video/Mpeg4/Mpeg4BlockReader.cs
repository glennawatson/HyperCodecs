// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads the texture of one block: the constant coefficient difference and the run and level events of ISO/IEC 14496-2 section 6.3.8.</summary>
internal static class Mpeg4BlockReader
{
    /// <summary>The bits of the run of a third escape code or of a reversible escape code.</summary>
    private const int EscapeRunBits = 6;

    /// <summary>The bits of the level of a third escape code.</summary>
    private const int EscapeLevelBits = 12;

    /// <summary>The bits of the level of a reversible escape code.</summary>
    private const int ReversibleLevelBits = 11;

    /// <summary>The bits that close a reversible escape code.</summary>
    private const int ReversibleEndBits = 5;

    /// <summary>The value of the bits that close a reversible escape code.</summary>
    private const uint ReversibleEnd = 0x10;

    /// <summary>The size above which the constant coefficient difference carries a marker bit.</summary>
    private const int MarkerSize = 8;

    /// <summary>The scan position after which no coefficient can follow.</summary>
    private const int LastPosition = Mpeg4Constants.BlockLength - 1;

    /// <summary>Reads the difference of an intra block's constant coefficient from its prediction.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="luminance">Whether the block is a luminance block.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="InvalidDataException">The size code is invalid.</exception>
    internal static int ReadConstantDifference(scoped ref MostSignificantBitReader bits, bool luminance)
    {
        var size = (luminance ? Mpeg4Codes.LuminanceSizes : Mpeg4Codes.ChrominanceSizes).Decode(ref bits);
        if (size < 0)
        {
            throw new InvalidDataException("An MPEG-4 block has an invalid constant coefficient size code.");
        }

        if (size == 0)
        {
            return 0;
        }

        var difference = Mpeg4Bits.ReadFolded(ref bits, size);
        if (size > MarkerSize)
        {
            bits.Skip(1);
        }

        return difference;
    }

    /// <summary>Reads the coefficient events of a block into a block of levels.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="table">The code to read events with.</param>
    /// <param name="reversible">Whether the code is one of the reversible ones, which escape differently.</param>
    /// <param name="scaling">The scale the levels take.</param>
    /// <param name="scan">The scan order, from scan position to raster position.</param>
    /// <param name="block">The block, in raster order; levels are written over what is there.</param>
    /// <param name="position">The scan position of the coefficient before the first event: -1, or 0 when the constant coefficient was read before.</param>
    /// <returns>The scan position of the last coefficient.</returns>
    /// <exception cref="InvalidDataException">The events are not valid.</exception>
    internal static int ReadEvents(
        scoped ref MostSignificantBitReader bits,
        Mpeg4RunLevelTable table,
        bool reversible,
        in Mpeg4Scaling scaling,
        scoped ReadOnlySpan<byte> scan,
        scoped Span<int> block,
        int position)
    {
        var current = position;
        while (true)
        {
            var symbol = table.Codes.Decode(ref bits);
            if (symbol < 0)
            {
                throw new InvalidDataException("An MPEG-4 block has an invalid coefficient code.");
            }

            var coefficient = ReadEvent(ref bits, table, symbol, reversible, scaling);
            current += coefficient.Run + 1;
            if (current > LastPosition || (current == LastPosition && !coefficient.Last))
            {
                throw new InvalidDataException("An MPEG-4 block has coefficients beyond its last position.");
            }

            block[scan[current]] = coefficient.Level;
            if (coefficient.Last)
            {
                return current;
            }
        }
    }

    /// <summary>Reads the rest of an event after its first symbol.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="table">The code the symbol came from.</param>
    /// <param name="symbol">The symbol.</param>
    /// <param name="reversible">Whether the code is one of the reversible ones.</param>
    /// <param name="scaling">The scale of the level.</param>
    /// <returns>The coefficient.</returns>
    /// <exception cref="InvalidDataException">The escape is invalid.</exception>
    private static Mpeg4CoefficientEvent ReadEvent(scoped ref MostSignificantBitReader bits, Mpeg4RunLevelTable table, int symbol, bool reversible, in Mpeg4Scaling scaling)
    {
        if (symbol != table.Escape)
        {
            return ReadPlain(ref bits, table, symbol, scaling);
        }

        return reversible ? ReadReversibleEscape(ref bits, scaling) : ReadEscape(ref bits, table, scaling);
    }

    /// <summary>Reads the sign of a coefficient that a table lists.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="table">The code the symbol came from.</param>
    /// <param name="symbol">The symbol.</param>
    /// <param name="scaling">The scale of the level.</param>
    /// <returns>The coefficient.</returns>
    private static Mpeg4CoefficientEvent ReadPlain(scoped ref MostSignificantBitReader bits, Mpeg4RunLevelTable table, int symbol, in Mpeg4Scaling scaling) =>
        new(table.Run(symbol), scaling.Apply(table.Level(symbol), bits.ReadBit()), table.IsLast(symbol));

    /// <summary>Reads one of the three escape codes of the ordinary coefficient code.</summary>
    /// <param name="bits">The reader, after the escape code.</param>
    /// <param name="table">The code the escape belongs to.</param>
    /// <param name="scaling">The scale of the level.</param>
    /// <returns>The coefficient.</returns>
    /// <exception cref="InvalidDataException">The escape is invalid.</exception>
    private static Mpeg4CoefficientEvent ReadEscape(scoped ref MostSignificantBitReader bits, Mpeg4RunLevelTable table, in Mpeg4Scaling scaling)
    {
        if (!bits.ReadBit())
        {
            var symbol = ReadListedSymbol(ref bits, table);
            var last = table.IsLast(symbol);
            var level = table.Level(symbol) + table.MaximumLevel(last, table.Run(symbol));
            return new(table.Run(symbol), scaling.Apply(level, bits.ReadBit()), last);
        }

        if (!bits.ReadBit())
        {
            var symbol = ReadListedSymbol(ref bits, table);
            var last = table.IsLast(symbol);
            var run = table.Run(symbol) + table.MaximumRun(last, table.Level(symbol)) + 1;
            return new(run, scaling.Apply(table.Level(symbol), bits.ReadBit()), last);
        }

        return ReadThirdEscape(ref bits, scaling);
    }

    /// <summary>Reads the third escape code, which carries its own last flag, run and level.</summary>
    /// <param name="bits">The reader, after the first two bits of the escape.</param>
    /// <param name="scaling">The scale of the level.</param>
    /// <returns>The coefficient.</returns>
    /// <exception cref="InvalidDataException">A marker bit is missing.</exception>
    private static Mpeg4CoefficientEvent ReadThirdEscape(scoped ref MostSignificantBitReader bits, in Mpeg4Scaling scaling)
    {
        var last = bits.ReadBit();
        var run = (int)bits.Read(EscapeRunBits);
        var firstMarker = bits.ReadBit();
        var level = bits.ReadSigned(EscapeLevelBits);
        var secondMarker = bits.ReadBit();
        return firstMarker && secondMarker
            ? new(run, scaling.ApplyEscaped(level), last)
            : throw new InvalidDataException("An MPEG-4 escape code is missing a marker bit.");
    }

    /// <summary>Reads the escape code of the reversible coefficient codes.</summary>
    /// <param name="bits">The reader, after the escape code.</param>
    /// <param name="scaling">The scale of the level.</param>
    /// <returns>The coefficient.</returns>
    /// <exception cref="InvalidDataException">A marker bit or the end bits are missing.</exception>
    private static Mpeg4CoefficientEvent ReadReversibleEscape(scoped ref MostSignificantBitReader bits, in Mpeg4Scaling scaling)
    {
        var firstMarker = bits.ReadBit();
        var last = bits.ReadBit();
        var run = (int)bits.Read(EscapeRunBits);
        var secondMarker = bits.ReadBit();
        var level = (int)bits.Read(ReversibleLevelBits);
        var end = bits.Read(ReversibleEndBits);
        return firstMarker && secondMarker && end == ReversibleEnd
            ? new(run, scaling.Apply(level, bits.ReadBit()), last)
            : throw new InvalidDataException("A reversible MPEG-4 escape code is not well formed.");
    }

    /// <summary>Reads the symbol that follows a first or second escape code.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="table">The code.</param>
    /// <returns>The event symbol.</returns>
    /// <exception cref="InvalidDataException">The code is invalid or is another escape.</exception>
    private static int ReadListedSymbol(scoped ref MostSignificantBitReader bits, Mpeg4RunLevelTable table)
    {
        var symbol = table.Codes.Decode(ref bits);
        return symbol < 0 || symbol == table.Escape
            ? throw new InvalidDataException("An MPEG-4 escape code is followed by an invalid coefficient code.")
            : symbol;
    }
}
