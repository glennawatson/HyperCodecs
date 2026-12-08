// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Builds and reads the canonical Huffman tables defined by T.81 Annex C.</summary>
internal static class JpegHuffman
{
    /// <summary>The number of average table selectors allowed in one lossless frame.</summary>
    internal const int TablesPerClass = 4;

    /// <summary>The combined number of average and detail tables.</summary>
    internal const int TableCount = TablesPerClass * 2;

    /// <summary>The longest JPEG Huffman code.</summary>
    internal const int CodeLengths = 16;

    /// <summary>The largest number of entries in one DHT definition.</summary>
    internal const int SymbolsPerTable = 256;

    /// <summary>The number of possible lookahead bytes in one prefix table.</summary>
    internal const int PrefixEntries = 1 << JpegEntropyBits.ByteBits;

    /// <summary>The size of the table class, identifier and code counts.</summary>
    private const int TablePrefix = 1 + CodeLengths;

    /// <summary>The difference with no following bits in category 16.</summary>
    private const int LargestDifference = 1 << (CodeLengths - 1);

    /// <summary>Reads DHT table definitions in the order specified by T.81 B.2.4.2.</summary>
    /// <param name="segment">The marker payload.</param>
    /// <param name="ranges">The canonical code ranges by length and table.</param>
    /// <param name="symbols">The symbols in code order by table.</param>
    /// <param name="prefixes">The byte-wide lookahead entries grouped by table.</param>
    /// <param name="protectedTables">The mask of container tables that the frame cannot change.</param>
    /// <returns>A bit mask of the table identifiers defined in the segment.</returns>
    /// <exception cref="InvalidDataException">The table is truncated, invalid, or redefines a container table.</exception>
    internal static int Define(ReadOnlySpan<byte> segment, Span<JpegHuffmanRange> ranges, Span<byte> symbols, Span<ushort> prefixes, int protectedTables)
    {
        var defined = 0;
        while (!segment.IsEmpty)
        {
            if (segment.Length < TablePrefix)
            {
                throw new InvalidDataException("Truncated JPEG Huffman table.");
            }

            var selector = segment[0];
            var number = selector & JpegHeader.NibbleMask;
            var tableClass = selector >> JpegHeader.NibbleBits;
            if (number >= TablesPerClass || tableClass > 1)
            {
                throw new InvalidDataException("Invalid JPEG Huffman table selector.");
            }

            var counts = segment[1..TablePrefix];
            var length = TableLength(counts, segment.Length - TablePrefix);
            var identifier = (tableClass * TablesPerClass) + number;
            if ((protectedTables & (1 << identifier)) != 0)
            {
                throw new InvalidDataException("JPEG frame redefines a container Huffman table.");
            }

            Build(counts, ranges.Slice(identifier * CodeLengths, CodeLengths));
            var values = segment.Slice(TablePrefix, length);
            values.CopyTo(symbols.Slice(identifier * SymbolsPerTable, length));
            BuildPrefixes(counts, values, prefixes.Slice(identifier * PrefixEntries, PrefixEntries));
            defined |= 1 << identifier;

            segment = segment[(TablePrefix + length)..];
        }

        return defined;
    }

    /// <summary>Reads a lossless sample difference after decoding its average category.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="category">The decoded difference category.</param>
    /// <returns>The signed difference to add to the predictor.</returns>
    /// <exception cref="InvalidDataException">The difference category is not valid for lossless JPEG.</exception>
    internal static int ReadDifference(scoped ref JpegEntropyBits bits, int category)
    {
        if (category > CodeLengths)
        {
            throw new InvalidDataException("Invalid JPEG lossless difference category.");
        }

        return category == CodeLengths ? LargestDifference : ReadMagnitude(ref bits, category);
    }

    /// <summary>Resolves long codes or codes too close to a marker for a full byte of lookahead.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="ranges">The canonical code ranges for the selected table.</param>
    /// <param name="symbols">The symbols in code order for the selected table.</param>
    /// <param name="prefix">The unmatched lookahead byte, or -1 when fewer bits were available.</param>
    /// <returns>The decoded symbol, or -1 when recovery reaches the physical end of input.</returns>
    /// <exception cref="InvalidDataException">No Huffman code matches the next entropy bits.</exception>
    internal static int ReadSlow(scoped ref JpegEntropyBits bits, ReadOnlySpan<JpegHuffmanRange> ranges, ReadOnlySpan<byte> symbols, int prefix)
    {
        var code = 0;
        if (prefix >= 0)
        {
            bits.Skip(JpegEntropyBits.ByteBits);
            ranges = ranges[JpegEntropyBits.ByteBits..];
            code = prefix;
        }

        foreach (var range in ranges)
        {
            code = (code << 1) | bits.Read(1);
            if (bits.FailedAtEnd)
            {
                return -1;
            }

            if (code < range.End && code >= range.First)
            {
                return symbols[range.Offset + code];
            }
        }

        throw new InvalidDataException("Invalid JPEG Huffman code.");
    }

    /// <summary>Reads the category bits as a signed JPEG magnitude.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="category">The encoded bit count.</param>
    /// <returns>The signed magnitude, or zero when the reader signals exhaustion.</returns>
    internal static int ReadMagnitude(scoped ref JpegEntropyBits bits, int category)
    {
        if (category == 0)
        {
            return 0;
        }

        var magnitude = bits.Read(category);
        if (bits.FailedAtEnd)
        {
            return 0;
        }

        return magnitude < (1 << (category - 1)) ? magnitude + 1 - (1 << category) : magnitude;
    }

    /// <summary>Counts the symbols and checks their storage fits the marker segment.</summary>
    /// <param name="counts">The number of symbols at each code length.</param>
    /// <param name="available">The bytes available for symbols.</param>
    /// <returns>The symbol count.</returns>
    /// <exception cref="InvalidDataException">The table declares an invalid or truncated symbol count.</exception>
    private static int TableLength(ReadOnlySpan<byte> counts, int available)
    {
        var length = 0;
        foreach (var count in counts)
        {
            length += count;
        }

        if (length == 0 || length > SymbolsPerTable || length > available)
        {
            throw new InvalidDataException("Invalid JPEG Huffman table length.");
        }

        return length;
    }

    /// <summary>Builds the valid code interval at each bit length following T.81 Annex C.</summary>
    /// <param name="counts">The number of symbols at each code length.</param>
    /// <param name="ranges">The destination ranges.</param>
    /// <exception cref="InvalidDataException">The table oversubscribes the code space or uses the reserved all-ones code.</exception>
    private static void Build(ReadOnlySpan<byte> counts, Span<JpegHuffmanRange> ranges)
    {
        var code = 0;
        var offset = 0;
        for (var index = 0; index < counts.Length; index++)
        {
            var end = code + counts[index];
            if (end >= (1 << (index + 1)))
            {
                throw new InvalidDataException("Oversubscribed JPEG Huffman table or reserved all-one code.");
            }

            ranges[index] = new(code, end, offset - code);
            offset += counts[index];
            code = end << 1;
        }
    }

    /// <summary>Expands short Annex C codes into contiguous runs of byte-wide prefixes.</summary>
    /// <param name="counts">The validated number of codes at each length.</param>
    /// <param name="symbols">The symbols ordered by their canonical codes.</param>
    /// <param name="prefixes">The table with packed code lengths and symbols.</param>
    private static void BuildPrefixes(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols, Span<ushort> prefixes)
    {
        var symbol = 0;
        for (var length = 1; length <= JpegEntropyBits.ByteBits; length++)
        {
            var repeats = 1 << (JpegEntropyBits.ByteBits - length);
            for (var index = 0; index < counts[length - 1]; index++)
            {
                prefixes[..repeats].Fill((ushort)((length << JpegEntropyBits.ByteBits) | symbols[symbol]));
                prefixes = prefixes[repeats..];
                symbol++;
            }
        }

        // A DHT can replace an earlier table with one that covers fewer prefixes.
        prefixes.Clear();
    }
}
