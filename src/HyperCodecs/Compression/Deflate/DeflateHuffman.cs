// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Compression.Deflate;

/// <summary>Constructs canonical Huffman codes in the order defined by RFC 1951 §3.2.2.</summary>
internal static class DeflateHuffman
{
    /// <summary>The longest Huffman code in a Deflate block.</summary>
    internal const int MaximumBits = 15;

    /// <summary>The number of canonical groups including the reserved group zero.</summary>
    internal const int RangeCount = MaximumBits + 1;

    /// <summary>The position of the symbol over the packed code length.</summary>
    private const int SymbolShift = 4;

    /// <summary>The code-length portion of an entry.</summary>
    private const int LengthMask = (1 << SymbolShift) - 1;

    /// <summary>Specifies which incomplete alphabets a dynamic header can represent.</summary>
    internal enum Alphabet
    {
        /// <summary>The complete code-length alphabet.</summary>
        Lengths = 0,

        /// <summary>The literal/length alphabet, which may contain only end of block.</summary>
        Literals = 1,

        /// <summary>The distance alphabet, which can also be empty when no match is used.</summary>
        Distances = 2,
    }

    /// <summary>Builds a direct prefix table and its canonical fallback in caller-owned scratch.</summary>
    /// <param name="lengths">The bit length assigned to each symbol.</param>
    /// <param name="lookup">The direct prefix storage.</param>
    /// <param name="lookupBits">The number of bits indexing the direct prefix storage.</param>
    /// <param name="ranges">The canonical ranges, one for each supported bit length.</param>
    /// <param name="symbols">The symbols in canonical order.</param>
    /// <param name="alphabet">The alphabet being built.</param>
    internal static void Build(ReadOnlySpan<byte> lengths, Span<ushort> lookup, int lookupBits, Span<DeflateCodeRange> ranges, Span<ushort> symbols, Alphabet alphabet)
    {
        lookup.Clear();
        Span<ushort> counts = stackalloc ushort[RangeCount];
        counts.Clear();
        foreach (var length in lengths)
        {
            counts[length]++;
        }

        Span<ushort> assigned = stackalloc ushort[RangeCount];
        BuildRanges(counts, ranges, assigned, alphabet, lengths.Length);
        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            var length = lengths[symbol];
            if (length == 0)
            {
                continue;
            }

            var range = ranges[length];
            var rank = assigned[length];
            assigned[length]++;
            symbols[range.FirstSymbol + rank] = (ushort)symbol;
            if (length > lookupBits)
            {
                continue;
            }

            Fill(lookup, range.FirstCode + rank, length, symbol);
        }
    }

    /// <summary>Reads a symbol, using the direct prefix first and the canonical ranges only for long codes.</summary>
    /// <param name="reader">The little-endian bit reservoir.</param>
    /// <param name="book">The active Huffman table.</param>
    /// <returns>The decoded alphabet symbol.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Read(scoped ref LeastSignificantBitReader reader, scoped DeflateCodeBook book)
    {
        var entry = book.Lookup[(int)reader.Peek(book.Bits)];
        if (entry != 0)
        {
            reader.Skip(entry & LengthMask);
            return entry >> SymbolShift;
        }

        return ReadLong(ref reader, book);
    }

    /// <summary>Stores a canonical code in every lookup entry with the same prefix.</summary>
    /// <param name="lookup">The direct lookup.</param>
    /// <param name="code">The code with its first bit at the top of its width.</param>
    /// <param name="length">The number of used bits.</param>
    /// <param name="symbol">The symbol represented by the code.</param>
    internal static void Fill(Span<ushort> lookup, int code, int length, int symbol)
    {
        var step = 1 << length;
        var entry = (ushort)((symbol << SymbolShift) | length);
        for (var index = Reverse((uint)code, length); index < lookup.Length; index += step)
        {
            lookup[index] = entry;
        }
    }

    /// <summary>Assigns the first code and sorted symbol to each nonempty length in the canonical tree.</summary>
    /// <param name="counts">The number of symbols of each length including absent ones.</param>
    /// <param name="ranges">The canonical ranges to write.</param>
    /// <param name="assigned">Scratch initialized with zero assigned symbols for each used length.</param>
    /// <param name="alphabet">The alphabet being built.</param>
    /// <param name="lengthCount">The total number of symbols including absent ones.</param>
    /// <exception cref="InvalidDataException">The Huffman code space is oversubscribed or illegally incomplete.</exception>
    private static void BuildRanges(ReadOnlySpan<ushort> counts, Span<DeflateCodeRange> ranges, Span<ushort> assigned, Alphabet alphabet, int lengthCount)
    {
        var code = 0;
        var slots = 1;
        var position = 0;
        for (var length = 1; length < RangeCount; length++)
        {
            var count = counts[length];
            slots = (slots << 1) - count;
            if (slots < 0)
            {
                throw new InvalidDataException("Oversubscribed Deflate Huffman alphabet.");
            }

            ranges[length] = new((ushort)code, (ushort)position, count);
            assigned[length] = 0;
            code = (code + count) << 1;
            position += count;
        }

        if (slots != 0 && !AllowsIncomplete(counts, alphabet, lengthCount))
        {
            throw new InvalidDataException("Incomplete Deflate Huffman alphabet.");
        }
    }

    /// <summary>Checks the one-bit singleton and empty distance exceptions to complete trees.</summary>
    /// <param name="counts">The count for each code length.</param>
    /// <param name="alphabet">The alphabet being validated.</param>
    /// <param name="lengthCount">The symbol count before omissions.</param>
    /// <returns>Whether the incomplete code space is permitted.</returns>
    private static bool AllowsIncomplete(ReadOnlySpan<ushort> counts, Alphabet alphabet, int lengthCount) =>
        (alphabet != Alphabet.Lengths && counts[1] == 1 && counts[0] == lengthCount - 1)
        || (alphabet == Alphabet.Distances && counts[0] == lengthCount);

    /// <summary>Decodes a symbol that did not fit in the direct table.</summary>
    /// <param name="reader">The little-endian bit reservoir.</param>
    /// <param name="book">The active codebook.</param>
    /// <returns>The decoded symbol.</returns>
    /// <exception cref="InvalidDataException">The bit prefix has no symbol.</exception>
    private static int ReadLong(scoped ref LeastSignificantBitReader reader, scoped DeflateCodeBook book)
    {
        // Only dynamic literal and distance books reach here: they carry ranges, and the complete fixed and
        // code-length books resolve every prefix in the direct lookup.
        var canonical = Reverse(reader.Peek(MaximumBits), MaximumBits);
        for (var width = book.Bits + 1; width <= MaximumBits; width++)
        {
            var range = book.Ranges[width];
            var index = (canonical >> (MaximumBits - width)) - range.FirstCode;
            if ((uint)index >= range.Count)
            {
                continue;
            }

            reader.Skip(width);
            return book.Symbols[range.FirstSymbol + index];
        }

        throw new InvalidDataException("Invalid Deflate Huffman code.");
    }

    /// <summary>Reverses a code within its active width to map wire and canonical order.</summary>
    /// <param name="code">The right-aligned code.</param>
    /// <param name="length">The number of bits to reverse.</param>
    /// <returns>The reversed code, still right-aligned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Reverse(uint code, int length)
    {
        const uint AlternatingBits = 0x5555;
        const uint AlternatingPairs = 0x3333;
        const uint AlternatingNibbles = 0x0F0F;
        const int Pair = 2;
        const int Nibble = 4;
        const int ByteBits = 8;
        const int WordBits = 16;
        code = ((code & AlternatingBits) << 1) | ((code >> 1) & AlternatingBits);
        code = ((code & AlternatingPairs) << Pair) | ((code >> Pair) & AlternatingPairs);
        code = ((code & AlternatingNibbles) << Nibble) | ((code >> Nibble) & AlternatingNibbles);
        var reversed = (code >> ByteBits) | ((code & byte.MaxValue) << ByteBits);
        return (int)(reversed >> (WordBits - length));
    }
}
