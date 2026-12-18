// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Compression.Deflate;

/// <summary>Reads the block-local Huffman trees defined by RFC 1951 §3.2.7.</summary>
internal static class DeflateDynamicBlock
{
    /// <summary>The largest valid literal/length alphabet, including end of block.</summary>
    private const int MaximumLiterals = 286;

    /// <summary>The largest declared distance alphabet, including reserved symbols.</summary>
    private const int MaximumDistances = 32;

    /// <summary>The width of the direct lookup for dynamic literal/length codes.</summary>
    private const int LiteralLookupBits = 9;

    /// <summary>The width of the direct lookup for dynamic distance codes.</summary>
    private const int DistanceLookupBits = 6;

    /// <summary>The width of the code-length table, covering even the longest code.</summary>
    private const int LengthLookupBits = 7;

    /// <summary>The number of bits in HLIT or HDIST.</summary>
    private const int AlphabetCountBits = 5;

    /// <summary>The number of bits in HCLEN.</summary>
    private const int LengthCountBits = 4;

    /// <summary>The smallest literal alphabet, ending at the end-of-block code.</summary>
    private const int MinimumLiterals = 257;

    /// <summary>The smallest code-length alphabet declared in a block.</summary>
    private const int MinimumLengthSymbols = 4;

    /// <summary>The number of possible code-length symbols including repeat codes.</summary>
    private const int LengthSymbols = 19;

    /// <summary>The number of bits that describes one code-length symbol's length.</summary>
    private const int LengthWidth = 3;

    /// <summary>The last literal code length before the repeat symbols start.</summary>
    private const int RepeatPrevious = 16;

    /// <summary>The repeat symbol for three through ten absent codes.</summary>
    private const int RepeatZeroShort = 17;

    /// <summary>Gets the order in which code-length alphabet lengths appear on the wire.</summary>
    private static ReadOnlySpan<byte> LengthOrder => [0x10, 0x11, 0x12, 0x00, 0x08, 0x07, 0x09, 0x06, 0x0A, 0x05, 0x0B, 0x04, 0x0C, 0x03, 0x0D, 0x02, 0x0E, 0x01, 0x0F];

    /// <summary>Builds both dynamic trees and decodes the compressed block into the output.</summary>
    /// <param name="reader">The bit reader positioned immediately after BTYPE.</param>
    /// <param name="destination">All output including the preceding blocks' match history.</param>
    /// <param name="position">The offset of the first unwritten byte.</param>
    /// <param name="window">The maximum permitted distance.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The dynamic table is malformed or omits the end-of-block symbol.</exception>
    internal static void Decode(scoped ref LeastSignificantBitReader reader, scoped Span<byte> destination, ref int position, int window, CancellationToken token)
    {
        var literals = MinimumLiterals + (int)reader.Read(AlphabetCountBits);
        var distances = 1 + (int)reader.Read(AlphabetCountBits);
        Span<byte> lengths = stackalloc byte[MaximumLiterals + MaximumDistances];
        ReadLengths(ref reader, lengths[..ValidateCount(literals, distances)]);
        if (lengths[DeflateBlocks.EndOfBlock] == 0)
        {
            throw new InvalidDataException("Deflate literal alphabet lacks an end-of-block code.");
        }

        Span<ushort> literalLookup = stackalloc ushort[1 << LiteralLookupBits];
        Span<ushort> distanceLookup = stackalloc ushort[1 << DistanceLookupBits];
        Span<ushort> symbols = stackalloc ushort[MaximumLiterals + MaximumDistances];
        Span<DeflateCodeRange> ranges = stackalloc DeflateCodeRange[DeflateHuffman.RangeCount + DeflateHuffman.RangeCount];
        var literalRanges = ranges[..DeflateHuffman.RangeCount];
        var distanceRanges = ranges[DeflateHuffman.RangeCount..];
        var literalSymbols = symbols[..literals];
        var distanceSymbols = symbols[literals..];
        DeflateHuffman.Build(lengths[..literals], literalLookup, LiteralLookupBits, literalRanges, literalSymbols, DeflateHuffman.Alphabet.Literals);
        DeflateHuffman.Build(lengths.Slice(literals, distances), distanceLookup, DistanceLookupBits, distanceRanges, distanceSymbols, DeflateHuffman.Alphabet.Distances);
        DeflateBlocks.DecodeCompressed(
            ref reader,
            new(literalLookup, LiteralLookupBits, literalRanges, literalSymbols),
            new(distanceLookup, DistanceLookupBits, distanceRanges, distanceSymbols),
            destination,
            ref position,
            window,
            token);
    }

    /// <summary>Checks the symbol counts before sizing the combined code-length array.</summary>
    /// <param name="literals">The declared literal/length symbol count.</param>
    /// <param name="distances">The declared distance symbol count.</param>
    /// <returns>The total number of code lengths to read.</returns>
    /// <exception cref="InvalidDataException">HLIT declares a reserved literal count.</exception>
    private static int ValidateCount(int literals, int distances) => literals <= MaximumLiterals
        ? literals + distances
        : throw new InvalidDataException("Invalid Deflate literal alphabet count.");

    /// <summary>Reads code lengths for both alphabets, including repeats across their boundary.</summary>
    /// <param name="reader">The reader positioned at HCLEN.</param>
    /// <param name="lengths">The combined literal/length and distance code lengths to fill.</param>
    /// <exception cref="InvalidDataException">The dynamic header is truncated.</exception>
    private static void ReadLengths(scoped ref LeastSignificantBitReader reader, scoped Span<byte> lengths)
    {
        var order = LengthOrder;
        Span<byte> codeLengths = stackalloc byte[LengthSymbols];
        codeLengths.Clear();
        var lengthCount = (int)reader.Read(LengthCountBits) + MinimumLengthSymbols;
        for (var index = 0; index < lengthCount; index++)
        {
            codeLengths[order[index]] = (byte)reader.Read(LengthWidth);
        }

        Span<ushort> lookup = stackalloc ushort[1 << LengthLookupBits];
        Span<ushort> symbols = stackalloc ushort[LengthSymbols];
        Span<DeflateCodeRange> ranges = stackalloc DeflateCodeRange[DeflateHuffman.RangeCount];
        DeflateHuffman.Build(codeLengths, lookup, LengthLookupBits, ranges, symbols, DeflateHuffman.Alphabet.Lengths);
        var book = new DeflateCodeBook(lookup, LengthLookupBits, [], []);
        var position = 0;
        while (position < lengths.Length)
        {
            var symbol = DeflateHuffman.Read(ref reader, book);
            if (symbol < RepeatPrevious)
            {
                lengths[position] = (byte)symbol;
                position++;
                continue;
            }

            position += ReadRepeat(ref reader, lengths, position, symbol);
        }

        if (reader.IsOverrun)
        {
            throw new InvalidDataException("Truncated Deflate dynamic header.");
        }
    }

    /// <summary>Fills one of the three repeat codes from RFC 1951 §3.2.7.</summary>
    /// <param name="reader">The reader positioned at the repeat count.</param>
    /// <param name="lengths">The combined code-length array.</param>
    /// <param name="position">The first unwritten length.</param>
    /// <param name="symbol">The repeat code.</param>
    /// <returns>The number of lengths written.</returns>
    /// <exception cref="InvalidDataException">The repeat starts without a previous code or exceeds the alphabet.</exception>
    private static int ReadRepeat(scoped ref LeastSignificantBitReader reader, scoped Span<byte> lengths, int position, int symbol)
    {
        const int ShortRepeat = 3;
        const int LongRepeat = 11;
        const int PreviousBits = 2;
        const int ShortBits = 3;
        const int LongBits = 7;
        var count = symbol switch
        {
            RepeatPrevious => ShortRepeat + (int)reader.Read(PreviousBits),
            RepeatZeroShort => ShortRepeat + (int)reader.Read(ShortBits),
            _ => LongRepeat + (int)reader.Read(LongBits),
        };
        if (count > lengths.Length - position || (position == 0 && symbol == RepeatPrevious))
        {
            throw new InvalidDataException("Deflate code-length repeat is outside the alphabet.");
        }

        lengths.Slice(position, count).Fill(symbol == RepeatPrevious ? lengths[position - 1] : (byte)0);
        return count;
    }
}
