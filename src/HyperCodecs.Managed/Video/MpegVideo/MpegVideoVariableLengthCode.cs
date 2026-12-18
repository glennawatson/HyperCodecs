// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Looks up bounded MPEG variable-length codes in prefix order.</summary>
internal static class MpegVideoVariableLengthCode
{
    /// <summary>The maximum length of a variable-length code in the Annex B tables.</summary>
    private const int PrefixBits = 16;

    /// <summary>The number of bits reserved for the decoded value in a packed table entry.</summary>
    private const int ValueBits = 12;

    /// <summary>The mask for the stored length minus one.</summary>
    private const uint LengthMask = 0xF;

    /// <summary>The mask for the decoded value.</summary>
    private const uint ValueMask = (1U << ValueBits) - 1;

    /// <summary>Decodes one symbol without reading beyond its picture unit.</summary>
    /// <param name="bits">The bounded MPEG bitstream cursor.</param>
    /// <param name="table">Left-aligned codewords sorted by their sixteen-bit prefixes.</param>
    /// <returns>The decoded symbol.</returns>
    /// <exception cref="InvalidDataException">The section ends inside a symbol or contains a reserved code.</exception>
    internal static int Read(scoped ref MostSignificantBitReader bits, ReadOnlySpan<uint> table)
    {
        var next = bits.Peek(PrefixBits);
        var index = Find(table, next);
        if (index < 0)
        {
            throw new InvalidDataException("Invalid MPEG variable-length code.");
        }

        var entry = table[index];
        var length = (int)((entry >> ValueBits) & LengthMask) + 1;
        var trailing = PrefixBits - length;
        if (bits.BitsLeft < length || (entry >> (PrefixBits + trailing)) != (next >> trailing))
        {
            throw new InvalidDataException("Invalid or incomplete MPEG variable-length code.");
        }

        bits.Skip(length);
        return (int)(entry & ValueMask);
    }

    /// <summary>Builds a direct value-to-code lookup from a decoder's prefix-sorted codebook.</summary>
    /// <param name="destination">The writable table indexed by decoded values.</param>
    /// <param name="prefixTable">The same symbols used by the decoder.</param>
    internal static void BuildWriteMap(Span<uint> destination, ReadOnlySpan<uint> prefixTable)
    {
        destination.Clear();
        foreach (var entry in prefixTable)
        {
            destination[(int)(entry & ValueMask)] = entry;
        }
    }

    /// <summary>Appends the codeword of a packed MPEG VLC entry.</summary>
    /// <param name="bits">The slice writer.</param>
    /// <param name="entry">The packed entry at an assigned value in a write map.</param>
    internal static void Write(scoped ref MostSignificantBitWriter bits, uint entry)
    {
        const int CodewordBits = PrefixBits + PrefixBits;
        var length = (int)((entry >> ValueBits) & LengthMask) + 1;
        bits.Write(entry >> (CodewordBits - length), length);
    }

    /// <summary>Finds the last table prefix not greater than the next input bits.</summary>
    /// <param name="table">The sorted prefixes with their packed values.</param>
    /// <param name="next">The sixteen input bits to compare.</param>
    /// <returns>The candidate table index, or minus one below the first entry.</returns>
    private static int Find(ReadOnlySpan<uint> table, uint next)
    {
        var first = 0;
        var end = table.Length;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if ((table[middle] >> PrefixBits) <= next)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        return first - 1;
    }
}
