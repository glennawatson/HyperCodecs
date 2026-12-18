// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Reads a user-supplied Huffman table segment according to T.88 Annex B.2.</summary>
internal static class CodedHuffmanTables
{
    /// <summary>The header size, including the flags and both signed bounds.</summary>
    private const int HeaderLength = 1 + sizeof(ulong);

    /// <summary>The reserved flag bit in the table header.</summary>
    private const byte ReservedFlag = 0x80;

    /// <summary>The flag for an out-of-band table line.</summary>
    private const byte OutOfBandFlag = 0x01;

    /// <summary>The mask selecting the three-bit width fields.</summary>
    private const byte WidthMask = 0x07;

    /// <summary>The position of the range-width field.</summary>
    private const int RangeWidthShift = 4;

    /// <summary>The common number of decoded lines held on the stack.</summary>
    private const int InlineLines = 16;

    /// <summary>Decodes a bounded table segment, including its optional out-of-band line.</summary>
    /// <param name="source">The complete bounded segment payload.</param>
    /// <param name="cancellationToken">Cancels reading table lines.</param>
    /// <returns>The canonical table and its rented storage.</returns>
    /// <exception cref="InvalidDataException">The header, line lengths or bounds are invalid.</exception>
    internal static HuffmanTable Rent(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < HeaderLength || (source[0] & ReservedFlag) != 0)
        {
            throw new InvalidDataException("The JBIG2 coded Huffman table header is invalid.");
        }

        var low = BinaryPrimitives.ReadInt32BigEndian(source[1..]);
        var high = BinaryPrimitives.ReadInt32BigEndian(source[(1 + sizeof(uint))..]);
        if (low >= high)
        {
            throw new InvalidDataException("The JBIG2 coded Huffman table bounds are not increasing.");
        }

        var flags = source[0];
        var prefixWidth = ((flags >> 1) & WidthMask) + 1;
        var rangeWidth = ((flags >> RangeWidthShift) & WidthMask) + 1;
        scoped var reader = new MostSignificantBitReader(source[HeaderLength..]);
        Span<HuffmanLine> inline = stackalloc HuffmanLine[InlineLines];
        scoped var lines = new DictionaryScratch<HuffmanLine>(inline);
        try
        {
            ReadNormalLines(ref reader, ref lines, low, high, prefixWidth, rangeWidth, cancellationToken);
            lines.Add(new((byte)HuffmanTable.ReadBits(ref reader, prefixWidth), HuffmanTable.MaximumRangeBits, (long)low - 1, HuffmanLineKind.LowerRange));
            lines.Add(new((byte)HuffmanTable.ReadBits(ref reader, prefixWidth), HuffmanTable.MaximumRangeBits, high));
            if ((flags & OutOfBandFlag) != 0)
            {
                lines.Add(new((byte)HuffmanTable.ReadBits(ref reader, prefixWidth), 0, 0, HuffmanLineKind.OutOfBand));
            }

            return HuffmanTable.Rent(lines.Values, cancellationToken);
        }
        finally
        {
            lines.Release();
        }
    }

    /// <summary>Reads the normal table lines and advances to the open-ended ranges.</summary>
    /// <param name="reader">The table bitstream.</param>
    /// <param name="lines">Scratch for the normal table lines in input order.</param>
    /// <param name="low">The first value in the table.</param>
    /// <param name="high">The first value in the upper open-ended range.</param>
    /// <param name="prefixWidth">The encoded width of a prefix length.</param>
    /// <param name="rangeWidth">The encoded width of a range length.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <exception cref="InvalidDataException">A line's range exceeds the format or the advertised high bound.</exception>
    private static void ReadNormalLines(
        scoped ref MostSignificantBitReader reader,
        scoped ref DictionaryScratch<HuffmanLine> lines,
        int low,
        int high,
        int prefixWidth,
        int rangeWidth,
        CancellationToken cancellationToken)
    {
        long current = low;
        while (current < high)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var prefix = (byte)HuffmanTable.ReadBits(ref reader, prefixWidth);
            var range = (byte)HuffmanTable.ReadBits(ref reader, rangeWidth);
            if (range > HuffmanTable.MaximumRangeBits)
            {
                throw new InvalidDataException("The JBIG2 coded Huffman range exceeds 32 bits.");
            }

            lines.Add(new(prefix, range, current));
            current += 1L << range;
        }

        if (current != high)
        {
            throw new InvalidDataException("A JBIG2 coded Huffman range extends beyond the upper bound.");
        }
    }
}
