// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>The symbol alphabets and additional lengths defined in RFC 8878 §3.1.1.3.2.</summary>
internal static class ZstandardSequenceCodes
{
    /// <summary>The size of the literal length alphabet.</summary>
    internal const int LiteralSymbolCount = 36;

    /// <summary>The size of the match length alphabet.</summary>
    internal const int MatchSymbolCount = 53;

    /// <summary>The size of the offset alphabet for offsets that fit a 32-bit frame destination.</summary>
    internal const int OffsetSymbolCount = 32;

    /// <summary>The maximum table accuracy for literal and match lengths.</summary>
    internal const int LengthAccuracy = 9;

    /// <summary>The maximum table accuracy for offsets.</summary>
    internal const int OffsetAccuracy = 8;

    /// <summary>The predefined table accuracy for literal and match lengths.</summary>
    internal const int PredefinedLengthAccuracy = 6;

    /// <summary>The predefined table accuracy for offsets.</summary>
    internal const int PredefinedOffsetAccuracy = 5;

    /// <summary>Gets the normalized default probabilities for literal lengths.</summary>
    internal static ReadOnlySpan<short> DefaultLiterals =>
    [
        0x04, 0x03, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 1, 1, 1,
        0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x03, 0x02, 1, 1, 1, 1, 1,
        -1, -1, -1, -1,
    ];

    /// <summary>Gets the normalized default probabilities for match lengths.</summary>
    internal static ReadOnlySpan<short> DefaultMatches =>
    [
        1, 0x04, 0x03, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, -1, -1,
        -1, -1, -1, -1, -1,
    ];

    /// <summary>Gets the normalized default probabilities for offsets.</summary>
    internal static ReadOnlySpan<short> DefaultOffsets =>
    [
        1, 1, 1, 1, 1, 1, 0x02, 0x02, 0x02, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, -1, -1, -1, -1, -1,
    ];

    /// <summary>Gets the number of extra bits after each literal length symbol.</summary>
    private static ReadOnlySpan<byte> LiteralLengthBits =>
    [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        1, 1, 1, 1, 0x02, 0x02, 0x03, 0x03, 0x04, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C,
        0x0D, 0x0E, 0x0F, 0x10,
    ];

    /// <summary>Gets the base number of literals for each symbol.</summary>
    private static ReadOnlySpan<int> LiteralLengthBase =>
    [
        0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F,
        0x10, 0x12, 0x14, 0x16, 0x18, 0x1C, 0x20, 0x28, 0x30, 0x40, 0x80, 0x100, 0x200, 0x400, 0x800, 0x1000,
        0x2000, 0x4000, 0x8000, 0x10000,
    ];

    /// <summary>Gets the number of extra bits after each match length symbol.</summary>
    private static ReadOnlySpan<byte> MatchLengthBits =>
    [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        1, 1, 1, 1, 0x02, 0x02, 0x03, 0x03, 0x04, 0x04, 0x05, 0x07, 0x08, 0x09, 0x0A, 0x0B,
        0x0C, 0x0D, 0x0E, 0x0F, 0x10,
    ];

    /// <summary>Gets the base length of a match for each symbol.</summary>
    private static ReadOnlySpan<int> MatchLengthBase =>
    [
        0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10, 0x11, 0x12,
        0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x20, 0x21, 0x22,
        0x23, 0x25, 0x27, 0x29, 0x2B, 0x2F, 0x33, 0x3B, 0x43, 0x53, 0x63, 0x83, 0x103, 0x203, 0x403, 0x803,
        0x1003, 0x2003, 0x4003, 0x8003, 0x10003,
    ];

    /// <summary>Decodes the number of literals using its symbol and any additional bits.</summary>
    /// <param name="symbol">The finite-state code.</param>
    /// <param name="bits">The reverse sequence bitstream.</param>
    /// <returns>The number of literal bytes to copy.</returns>
    internal static int ReadLiteralLength(byte symbol, scoped ref ZstandardReverseBits bits) => LiteralLengthBase[symbol] + (int)bits.Read(LiteralLengthBits[symbol]);

    /// <summary>Decodes a match's byte count using its symbol and any additional bits.</summary>
    /// <param name="symbol">The finite-state code.</param>
    /// <param name="bits">The reverse sequence bitstream.</param>
    /// <returns>The number of earlier bytes to copy.</returns>
    internal static int ReadMatchLength(byte symbol, scoped ref ZstandardReverseBits bits) => MatchLengthBase[symbol] + (int)bits.Read(MatchLengthBits[symbol]);

    /// <summary>Decodes the encoded offset value, including repeat-offset codes.</summary>
    /// <param name="symbol">The number of extra bits stored for this offset.</param>
    /// <param name="bits">The reverse sequence bitstream.</param>
    /// <returns>The encoded distance or repeat code.</returns>
    internal static uint ReadOffset(byte symbol, scoped ref ZstandardReverseBits bits) => (1U << symbol) + bits.Read(symbol);

    /// <summary>Finds the exact sequence representation of a literal count.</summary>
    /// <param name="length">The uncompressed literal count.</param>
    /// <returns>The symbol and its extra bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ZstandardEncodedValue EncodeLiteralLength(int length) => EncodeLength(length, LiteralLengthBase, LiteralLengthBits);

    /// <summary>Finds the exact sequence representation of a match length.</summary>
    /// <param name="length">The number of earlier bytes to copy.</param>
    /// <returns>The symbol and its extra bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ZstandardEncodedValue EncodeMatchLength(int length) => EncodeLength(length, MatchLengthBase, MatchLengthBits);

    /// <summary>Encodes a direct backward distance instead of referring to the repeat-offset history.</summary>
    /// <param name="distance">The exact match distance.</param>
    /// <returns>The symbol and its extra bits.</returns>
    internal static ZstandardEncodedValue EncodeDistance(int distance)
    {
        const uint RepeatCount = 3;
        var offset = (uint)distance + RepeatCount;
        var symbol = BitOperations.Log2(offset);
        return new(symbol, offset - (1U << symbol), symbol);
    }

    /// <summary>Maps a length to the largest symbol base not exceeding it.</summary>
    /// <param name="length">The decoded length to represent.</param>
    /// <param name="bases">The ascending base values of the selected alphabet.</param>
    /// <param name="bitCounts">The extra-bit width of each symbol.</param>
    /// <returns>The symbol and the distance above its base.</returns>
    private static ZstandardEncodedValue EncodeLength(int length, ReadOnlySpan<int> bases, ReadOnlySpan<byte> bitCounts)
    {
        var index = bases.BinarySearch(length);
        var symbol = index >= 0 ? index : ~index - 1;
        return new(symbol, (uint)(length - bases[symbol]), bitCounts[symbol]);
    }
}
