// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Restores the literal bytes at the start of a compressed block as defined by RFC 8878 §3.1.1.3.1.</summary>
internal static class ZstandardLiterals
{
    /// <summary>The literals are stored verbatim.</summary>
    private const int Raw = 0;

    /// <summary>The payload is a single repeated byte.</summary>
    private const int RunLength = 1;

    /// <summary>The literal bitstreams are preceded by a new tree.</summary>
    private const int WithTree = 2;

    /// <summary>The widths of the mode and format fields in the header.</summary>
    private const int ModeBits = 2;

    /// <summary>The widths of the compressed and regenerated sizes in the short Huffman header.</summary>
    private const int ShortSizeBits = 10;

    /// <summary>The extra bits per byte added to a Huffman header.</summary>
    private const int SizeStep = 4;

    /// <summary>The fixed header size for the short Huffman size format.</summary>
    private const int ShortHuffmanHeader = 3;

    /// <summary>The number of compressed stream lengths stored in the jump table.</summary>
    private const int JumpCount = 3;

    /// <summary>The number of independent streams in the wide Huffman format.</summary>
    private const int StreamCount = 4;

    /// <summary>Returns the complete literal list and updates the current prefix table if needed.</summary>
    /// <param name="block">The packed compressed block.</param>
    /// <param name="scratch">Working storage bounded by the current frame's maximum block size.</param>
    /// <param name="prefixTable">The reusable Huffman lookup.</param>
    /// <param name="prefixDepth">The previous prefix depth, or zero when there is no previous tree.</param>
    /// <param name="consumed">The number of literal-section bytes before the sequences.</param>
    /// <returns>The available literal bytes, taken directly from the source if uncompressed.</returns>
    /// <exception cref="InvalidDataException">A literal section is invalid or exceeds the block limits.</exception>
    internal static ReadOnlySpan<byte> Read(
        ReadOnlySpan<byte> block,
        Span<byte> scratch,
        Span<ushort> prefixTable,
        scoped ref int prefixDepth,
        out int consumed)
    {
        var layout = ReadLayout(block);
        if (layout.PlainLength > scratch.Length || layout.PackedLength > block.Length - layout.HeaderLength)
        {
            throw new InvalidDataException("A Zstandard literals section exceeds the declared block limits.");
        }

        consumed = layout.HeaderLength + layout.PackedLength;
        var payload = block.Slice(layout.HeaderLength, layout.PackedLength);
        if (layout.Mode == Raw)
        {
            return payload;
        }

        var result = scratch[..layout.PlainLength];
        if (layout.Mode == RunLength)
        {
            result.Fill(payload[0]);
        }
        else
        {
            ReadHuffman(payload, result, layout, prefixTable, ref prefixDepth);
        }

        return result;
    }

    /// <summary>Reads the little-endian sizes and stream count from the literal header.</summary>
    /// <param name="source">The block starting at its literals header.</param>
    /// <returns>The decoded literal layout.</returns>
    /// <exception cref="InvalidDataException">The supplied bytes do not include a complete header.</exception>
    private static ZstandardLiteralsLayout ReadLayout(ReadOnlySpan<byte> source)
    {
        var bits = new LeastSignificantBitReader(source);
        var mode = (int)bits.Read(ModeBits);
        var format = (int)bits.Peek(ModeBits);
        var layout = mode <= RunLength ? ReadPlainLayout(ref bits, mode, format) : ReadHuffmanLayout(ref bits, mode, format);
        return bits.IsOverrun ? throw new InvalidDataException("Truncated Zstandard literals header.") : layout;
    }

    /// <summary>Reads a size for verbatim or run-length literals.</summary>
    /// <param name="bits">The header bits immediately after the mode.</param>
    /// <param name="mode">The selected uncompressed or run-length mode.</param>
    /// <param name="format">The available bits describing the size width.</param>
    /// <returns>The packed and expanded sizes.</returns>
    private static ZstandardLiteralsLayout ReadPlainLayout(scoped ref LeastSignificantBitReader bits, int mode, int format)
    {
        const int ShortBits = 5;
        const int MediumBits = 12;
        const int LongBits = 20;
        if ((format & 1) == 0)
        {
            bits.Skip(1);
            var length = (int)bits.Read(ShortBits);
            return new(mode, 1, mode == Raw ? length : 1, length, false);
        }

        bits.Skip(ModeBits);
        var shortLength = format == 1;
        var expanded = (int)bits.Read(shortLength ? MediumBits : LongBits);
        return new(mode, shortLength ? sizeof(ushort) : ShortHuffmanHeader, mode == Raw ? expanded : 1, expanded, false);
    }

    /// <summary>Reads both sizes of a Huffman literals section.</summary>
    /// <param name="bits">The header bits immediately after the mode.</param>
    /// <param name="mode">Whether a new Huffman tree is present.</param>
    /// <param name="format">The stream-count and width selector.</param>
    /// <returns>The packed and expanded sizes and stream count.</returns>
    private static ZstandardLiteralsLayout ReadHuffmanLayout(scoped ref LeastSignificantBitReader bits, int mode, int format)
    {
        bits.Skip(ModeBits);
        var extensionBytes = Math.Max(0, format - 1);
        var width = ShortSizeBits + (extensionBytes * SizeStep);
        var expanded = (int)bits.Read(width);
        var packed = (int)bits.Read(width);
        return new(mode, ShortHuffmanHeader + extensionBytes, packed, expanded, format != 0);
    }

    /// <summary>Reads one or four Huffman streams, using a new tree only where the block contains one.</summary>
    /// <param name="payload">The packed literal section after its size fields.</param>
    /// <param name="destination">The storage for regenerated literals.</param>
    /// <param name="layout">The literal section dimensions and mode.</param>
    /// <param name="table">The current prefix lookup.</param>
    /// <param name="depth">The current prefix width, updated when a tree is stored.</param>
    /// <exception cref="InvalidDataException">The required Huffman tree is unavailable.</exception>
    private static void ReadHuffman(ReadOnlySpan<byte> payload, Span<byte> destination, in ZstandardLiteralsLayout layout, Span<ushort> table, ref int depth)
    {
        if (layout.Mode == WithTree)
        {
            payload = payload[ZstandardHuffmanTable.Read(payload, table, out depth)..];
        }

        if (depth == 0)
        {
            throw new InvalidDataException("A Zstandard literals block references an unavailable Huffman tree.");
        }

        if (layout.FourStreams)
        {
            ReadFourStreams(payload, destination, table, depth);
        }
        else
        {
            ZstandardHuffmanTable.Decode(payload, destination, table, depth);
        }
    }

    /// <summary>Decodes four independent streams whose lengths are described by the jump table.</summary>
    /// <param name="payload">The jump table followed by the four streams.</param>
    /// <param name="destination">The output literals in stream order.</param>
    /// <param name="table">The current prefix lookup.</param>
    /// <param name="depth">The current prefix width.</param>
    /// <exception cref="InvalidDataException">The jump table or one of its streams exceeds the input or output.</exception>
    private static void ReadFourStreams(ReadOnlySpan<byte> payload, Span<byte> destination, ReadOnlySpan<ushort> table, int depth)
    {
        const int JumpBytes = JumpCount * sizeof(ushort);
        var groupSize = (destination.Length + JumpCount) / StreamCount;
        if (payload.Length < JumpBytes || groupSize * JumpCount > destination.Length)
        {
            throw new InvalidDataException("Invalid Zstandard literal stream jump table.");
        }

        var source = payload[JumpBytes..];
        for (var stream = 0; stream < JumpCount; stream++)
        {
            var length = BinaryPrimitives.ReadUInt16LittleEndian(payload[(stream * sizeof(ushort))..]);
            if (length > source.Length)
            {
                throw new InvalidDataException("A Zstandard literal stream extends past the compressed block.");
            }

            ZstandardHuffmanTable.Decode(source[..length], destination[..groupSize], table, depth);
            source = source[length..];
            destination = destination[groupSize..];
        }

        ZstandardHuffmanTable.Decode(source, destination, table, depth);
    }
}
