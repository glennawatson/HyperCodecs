// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>The three finite-state decoding tables retained between blocks of one frame.</summary>
internal ref struct ZstandardSequenceTables
{
    /// <summary>The total storage needed for all three sequence tables.</summary>
    internal const int TotalEntries = LengthTableEntries + OffsetTableEntries + LengthTableEntries;

    /// <summary>The maximum states of a literal or match length alphabet.</summary>
    private const int LengthTableEntries = 1 << ZstandardSequenceCodes.LengthAccuracy;

    /// <summary>The maximum states in the offset alphabet.</summary>
    private const int OffsetTableEntries = 1 << ZstandardSequenceCodes.OffsetAccuracy;

    /// <summary>Selects a two-bit table mode from the header byte.</summary>
    private const int ModeMask = 0x03;

    /// <summary>The offset from the low bit of the modes byte to the match length mode.</summary>
    private const int MatchModeShift = 2;

    /// <summary>The offset from the low bit of the modes byte to the match offset mode.</summary>
    private const int OffsetModeShift = 4;

    /// <summary>The offset from the low bit of the modes byte to the literal length mode.</summary>
    private const int LiteralModeShift = 6;

    /// <summary>The literal length table and its current accuracy.</summary>
    private ZstandardSequenceTable _literalLengths;

    /// <summary>The match offset table and its current accuracy.</summary>
    private ZstandardSequenceTable _offsets;

    /// <summary>The match length table and its current accuracy.</summary>
    private ZstandardSequenceTable _matchLengths;

    /// <summary>Initializes a new instance of the <see cref="ZstandardSequenceTables"/> struct.</summary>
    /// <param name="entries">The storage for all three maximum-size tables.</param>
    internal ZstandardSequenceTables(Span<ZstandardFiniteStateEntry> entries)
    {
        _literalLengths = new(entries[..LengthTableEntries]);
        _offsets = new(entries.Slice(LengthTableEntries, OffsetTableEntries));
        _matchLengths = new(entries[(LengthTableEntries + OffsetTableEntries)..]);
    }

    /// <summary>Applies the compressed-block table modes and descriptions, in wire order.</summary>
    /// <param name="source">The modes byte and the table descriptions before the sequence bitstream.</param>
    /// <returns>The number of bytes consumed by the modes and table descriptions.</returns>
    /// <exception cref="InvalidDataException">The modes byte is missing or contains nonzero reserved bits.</exception>
    internal int ReadHeader(scoped ReadOnlySpan<byte> source)
    {
        if (source.IsEmpty || (source[0] & ModeMask) != 0)
        {
            throw new InvalidDataException("The Zstandard sequence table modes byte is invalid.");
        }

        var modes = source[0];
        var literalBytes = _literalLengths.Read(
            modes >> LiteralModeShift,
            new(ZstandardSequenceCodes.LiteralSymbolCount, ZstandardSequenceCodes.LengthAccuracy, ZstandardSequenceCodes.PredefinedLengthAccuracy, ZstandardSequenceCodes.DefaultLiterals),
            source[1..]);
        var offsetBytes = _offsets.Read(
            (modes >> OffsetModeShift) & ModeMask,
            new(ZstandardSequenceCodes.OffsetSymbolCount, ZstandardSequenceCodes.OffsetAccuracy, ZstandardSequenceCodes.PredefinedOffsetAccuracy, ZstandardSequenceCodes.DefaultOffsets),
            source[(1 + literalBytes)..]);
        var matchBytes = _matchLengths.Read(
            (modes >> MatchModeShift) & ModeMask,
            new(ZstandardSequenceCodes.MatchSymbolCount, ZstandardSequenceCodes.LengthAccuracy, ZstandardSequenceCodes.PredefinedLengthAccuracy, ZstandardSequenceCodes.DefaultMatches),
            source[(1 + literalBytes + offsetBytes)..]);
        return 1 + literalBytes + offsetBytes + matchBytes;
    }

    /// <summary>Initializes the three table states in the order written by the format.</summary>
    /// <param name="bits">The reverse sequence bitstream.</param>
    /// <returns>The first state of each sequence alphabet.</returns>
    internal readonly ZstandardSequenceStates ReadInitialStates(scoped ref ZstandardReverseBits bits) => new(
        (int)bits.Read(_literalLengths.Accuracy),
        (int)bits.Read(_offsets.Accuracy),
        (int)bits.Read(_matchLengths.Accuracy));

    /// <summary>Reads one sequence and, except for the last sequence, advances to the next state of each table.</summary>
    /// <param name="states">The current table states.</param>
    /// <param name="bits">The reverse sequence bitstream.</param>
    /// <param name="followedBySequence">Whether the bitstream contains transitions for another sequence.</param>
    /// <returns>The next literal count, offset code and match length.</returns>
    internal readonly ZstandardSequence ReadSequence(scoped ref ZstandardSequenceStates states, scoped ref ZstandardReverseBits bits, bool followedBySequence)
    {
        var offset = _offsets.GetEntry(states.Offset);
        var match = _matchLengths.GetEntry(states.MatchLength);
        var literals = _literalLengths.GetEntry(states.LiteralLength);
        var offsetValue = ZstandardSequenceCodes.ReadOffset(offset.Symbol, ref bits);
        var matchLength = ZstandardSequenceCodes.ReadMatchLength(match.Symbol, ref bits);
        var literalLength = ZstandardSequenceCodes.ReadLiteralLength(literals.Symbol, ref bits);
        if (followedBySequence)
        {
            var nextLiteral = NextState(literals, ref bits);
            var nextMatch = NextState(match, ref bits);
            var nextOffset = NextState(offset, ref bits);
            states = new(nextLiteral, nextOffset, nextMatch);
        }

        return new(literalLength, matchLength, offsetValue);
    }

    /// <summary>Reads the bit-coded displacement from the current transition's first target.</summary>
    /// <param name="entry">The transition to apply.</param>
    /// <param name="bits">The reverse sequence bitstream.</param>
    /// <returns>The next finite-state table index.</returns>
    private static int NextState(ZstandardFiniteStateEntry entry, scoped ref ZstandardReverseBits bits) => entry.Baseline + (int)bits.Read(entry.BitCount);
}
