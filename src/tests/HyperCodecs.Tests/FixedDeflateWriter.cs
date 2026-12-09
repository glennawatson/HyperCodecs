// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes a raw deflate stream of one final fixed-Huffman block, so a test can say exactly which bytes to copy from earlier data.</summary>
internal sealed class FixedDeflateWriter
{
    /// <summary>The end-of-block symbol.</summary>
    private const int EndOfBlock = 0x100;

    /// <summary>The first length symbol.</summary>
    private const int FirstLengthSymbol = 0x101;

    /// <summary>The bits of a distance code.</summary>
    private const int DistanceCodeBits = 5;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The block type of a fixed-Huffman block.</summary>
    private const int FixedBlockType = 1;

    /// <summary>The bits of the block type.</summary>
    private const int BlockTypeBits = 2;

    /// <summary>The first literal that has a nine-bit code.</summary>
    private const int FirstLongLiteral = 0x90;

    /// <summary>The first symbol that has a seven-bit code.</summary>
    private const int FirstSevenBitSymbol = 0x100;

    /// <summary>The first symbol that has an eight-bit code again, after the seven-bit symbols.</summary>
    private const int FirstLateEightBitSymbol = 0x118;

    /// <summary>The code of the first eight-bit literal.</summary>
    private const int EightBitLiteralBase = 0x30;

    /// <summary>The code of the first nine-bit literal.</summary>
    private const int NineBitLiteralBase = 0x190;

    /// <summary>The code of the first late eight-bit symbol.</summary>
    private const int LateEightBitBase = 0xC0;

    /// <summary>The bits of a seven-bit code.</summary>
    private const int SevenBits = 7;

    /// <summary>The bits of an eight-bit code.</summary>
    private const int EightBits = 8;

    /// <summary>The bits of a nine-bit code.</summary>
    private const int NineBits = 9;

    /// <summary>The bytes written so far.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>The bits not yet written as a whole byte.</summary>
    private int _bitBuffer;

    /// <summary>The number of bits in <see cref="_bitBuffer"/>.</summary>
    private int _bitCount;

    /// <summary>Initializes a new instance of the <see cref="FixedDeflateWriter"/> class, starting the final fixed-Huffman block.</summary>
    internal FixedDeflateWriter()
    {
        WriteBits(1, 1);
        WriteBits(FixedBlockType, BlockTypeBits);
    }

    /// <summary>Gets the first match length of each length symbol, from symbol 257.</summary>
    private static ReadOnlySpan<int> LengthBases =>
    [
        0x3, 0x4, 0x5, 0x6, 0x7, 0x8, 0x9, 0xA, 0xB, 0xD, 0xF, 0x11, 0x13, 0x17, 0x1B,
        0x1F, 0x23, 0x2B, 0x33, 0x3B, 0x43, 0x53, 0x63, 0x73, 0x83, 0xA3, 0xC3, 0xE3, 0x102,
    ];

    /// <summary>Gets the extra bits of each length symbol.</summary>
    private static ReadOnlySpan<int> LengthExtraBits =>
    [
        0x0, 0x0, 0x0, 0x0, 0x0, 0x0, 0x0, 0x0, 0x1, 0x1, 0x1, 0x1, 0x2, 0x2, 0x2,
        0x2, 0x3, 0x3, 0x3, 0x3, 0x4, 0x4, 0x4, 0x4, 0x5, 0x5, 0x5, 0x5, 0x0,
    ];

    /// <summary>Gets the first distance of each distance symbol.</summary>
    private static ReadOnlySpan<int> DistanceBases =>
    [
        0x1, 0x2, 0x3, 0x4, 0x5, 0x7, 0x9, 0xD, 0x11, 0x19, 0x21, 0x31, 0x41, 0x61, 0x81,
        0xC1, 0x101, 0x181, 0x201, 0x301, 0x401, 0x601, 0x801, 0xC01, 0x1001, 0x1801, 0x2001, 0x3001, 0x4001, 0x6001,
    ];

    /// <summary>Gets the extra bits of each distance symbol.</summary>
    private static ReadOnlySpan<int> DistanceExtraBits =>
    [
        0x0, 0x0, 0x0, 0x0, 0x1, 0x1, 0x2, 0x2, 0x3, 0x3, 0x4, 0x4, 0x5, 0x5, 0x6,
        0x6, 0x7, 0x7, 0x8, 0x8, 0x9, 0x9, 0xA, 0xA, 0xB, 0xB, 0xC, 0xC, 0xD, 0xD,
    ];

    /// <summary>Writes a literal byte.</summary>
    /// <param name="value">The byte.</param>
    /// <returns>The writer.</returns>
    internal FixedDeflateWriter Literal(int value)
    {
        WriteSymbol(value);
        return this;
    }

    /// <summary>Writes a literal or length symbol as it is, including the reserved ones a decoder must refuse.</summary>
    /// <param name="symbol">The symbol, from 0 to 287.</param>
    /// <returns>The writer.</returns>
    internal FixedDeflateWriter Symbol(int symbol)
    {
        WriteSymbol(symbol);
        return this;
    }

    /// <summary>Writes a distance code with no extra bits, including the reserved ones a decoder must refuse.</summary>
    /// <param name="code">The five-bit distance code.</param>
    /// <returns>The writer.</returns>
    internal FixedDeflateWriter DistanceCode(int code)
    {
        WriteReversed(code, DistanceCodeBits);
        return this;
    }

    /// <summary>Writes a copy of earlier bytes. They may be bytes of the priming data that came before the stream.</summary>
    /// <param name="length">The bytes to copy, from 3 to 258.</param>
    /// <param name="distance">How far back the copy starts, from 1 to 32768.</param>
    /// <returns>The writer.</returns>
    internal FixedDeflateWriter Match(int length, int distance)
    {
        var lengthIndex = LengthBases.Length - 1;
        while (LengthBases[lengthIndex] > length)
        {
            lengthIndex--;
        }

        WriteSymbol(FirstLengthSymbol + lengthIndex);
        WriteBits(length - LengthBases[lengthIndex], LengthExtraBits[lengthIndex]);
        var distanceIndex = DistanceBases.Length - 1;
        while (DistanceBases[distanceIndex] > distance)
        {
            distanceIndex--;
        }

        WriteReversed(distanceIndex, DistanceCodeBits);
        WriteBits(distance - DistanceBases[distanceIndex], DistanceExtraBits[distanceIndex]);
        return this;
    }

    /// <summary>Copies a run of earlier bytes with as many matches as it takes.</summary>
    /// <param name="count">The bytes to copy.</param>
    /// <param name="distance">How far back the copy starts.</param>
    /// <returns>The writer.</returns>
    internal FixedDeflateWriter Copy(int count, int distance)
    {
        const int LongestMatch = 258;
        const int ShortestMatch = 3;
        while (count > 0)
        {
            var length = Math.Min(count, LongestMatch);

            // A last piece shorter than a match is folded into the one before it.
            if (count - length is > 0 and < ShortestMatch)
            {
                length = count - ShortestMatch;
            }

            _ = Match(length, distance);
            count -= length;
        }

        return this;
    }

    /// <summary>Ends the block and gives the stream.</summary>
    /// <returns>The deflate bytes, with no zlib header or trailer.</returns>
    internal byte[] ToArray()
    {
        WriteSymbol(EndOfBlock);
        if (_bitCount > 0)
        {
            _bytes.Add((byte)_bitBuffer);
            _bitBuffer = 0;
            _bitCount = 0;
        }

        return [.. _bytes];
    }

    /// <summary>Writes a literal or length symbol with its fixed Huffman code.</summary>
    /// <param name="symbol">The symbol.</param>
    private void WriteSymbol(int symbol)
    {
        if (symbol < FirstLongLiteral)
        {
            WriteReversed(EightBitLiteralBase + symbol, EightBits);
        }
        else if (symbol < FirstSevenBitSymbol)
        {
            WriteReversed(NineBitLiteralBase + symbol - FirstLongLiteral, NineBits);
        }
        else if (symbol < FirstLateEightBitSymbol)
        {
            WriteReversed(symbol - FirstSevenBitSymbol, SevenBits);
        }
        else
        {
            WriteReversed(LateEightBitBase + symbol - FirstLateEightBitSymbol, EightBits);
        }
    }

    /// <summary>Writes a Huffman code, whose bits go from the most significant first.</summary>
    /// <param name="code">The code.</param>
    /// <param name="count">The bits in the code.</param>
    private void WriteReversed(int code, int count)
    {
        for (var bit = count - 1; bit >= 0; bit--)
        {
            WriteBits((code >> bit) & 1, 1);
        }
    }

    /// <summary>Writes bits from the least significant first.</summary>
    /// <param name="value">The bits.</param>
    /// <param name="count">The number of bits.</param>
    private void WriteBits(int value, int count)
    {
        for (var bit = 0; bit < count; bit++)
        {
            _bitBuffer |= ((value >> bit) & 1) << _bitCount;
            _bitCount++;
            if (_bitCount != ByteBits)
            {
                continue;
            }

            _bytes.Add((byte)_bitBuffer);
            _bitBuffer = 0;
            _bitCount = 0;
        }
    }
}
