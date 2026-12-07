// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Webp;

/// <summary>Writes the simple and normal prefix descriptions in RFC 9649 §3.7.2.1.</summary>
internal static class WebpEncodeTree
{
    /// <summary>The size of the alphabet used to describe normal prefix lengths.</summary>
    private const int LengthAlphabet = 19;

    /// <summary>The number of bits in one code-length code length.</summary>
    private const int LengthBits = 3;

    /// <summary>The largest length expressible in a code-length alphabet.</summary>
    private const int MaximumLength = (1 << LengthBits) - 1;

    /// <summary>The minimum number of lengths represented by the code-length header.</summary>
    private const int MinimumLengths = 4;

    /// <summary>The number of bits encoding the length count beyond its minimum.</summary>
    private const int CountBits = 4;

    /// <summary>The width of an ordinary byte symbol.</summary>
    private const int SymbolBits = 8;

    /// <summary>Gets the transmission order of the code-length alphabet.</summary>
    private static ReadOnlySpan<byte> Order =>
        [0x11, 0x12, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x10, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];

    /// <summary>Writes the smallest simple description, or describes a general canonical tree.</summary>
    /// <param name="bits">The destination or bit counter.</param>
    /// <param name="lengths">The tree lengths in ascending symbol order.</param>
    internal static void Write(scoped ref WebpEncodeBits bits, scoped ReadOnlySpan<byte> lengths)
    {
        var first = -1;
        var second = -1;
        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            if (lengths[symbol] == 0)
            {
                continue;
            }

            if (symbol > byte.MaxValue || second != -1)
            {
                WriteNormal(ref bits, lengths);
                return;
            }

            if (first == -1)
            {
                first = symbol;
            }
            else
            {
                second = symbol;
            }
        }

        WriteSimple(ref bits, (byte)first, second);
    }

    /// <summary>Writes a singleton tree without an output bit for the symbol itself.</summary>
    /// <param name="bits">The destination or bit counter.</param>
    /// <param name="symbol">The single symbol in the tree.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Singleton(scoped ref WebpEncodeBits bits, byte symbol) => WriteSimple(ref bits, symbol, -1);

    /// <summary>Writes one or two byte symbols in canonical order.</summary>
    /// <param name="bits">The destination or bit counter.</param>
    /// <param name="first">The smaller symbol.</param>
    /// <param name="second">The optional second symbol, or minus one when omitted.</param>
    private static void WriteSimple(scoped ref WebpEncodeBits bits, byte first, int second)
    {
        bits.Write(1, 1);
        bits.Write(second == -1 ? 0U : 1U, 1);
        bits.Write(first <= 1 ? 0U : 1U, 1);
        bits.Write(first, first <= 1 ? 1 : SymbolBits);
        if (second != -1)
        {
            bits.Write((uint)second, SymbolBits);
        }
    }

    /// <summary>Builds and writes a second prefix tree to encode literal lengths and runs.</summary>
    /// <param name="bits">The destination or bit counter.</param>
    /// <param name="lengths">The tree lengths in ascending symbol order.</param>
    private static void WriteNormal(scoped ref WebpEncodeBits bits, scoped ReadOnlySpan<byte> lengths)
    {
        Span<int> frequencies = stackalloc int[LengthAlphabet];
        frequencies.Clear();
        Span<byte> descriptionLengths = stackalloc byte[LengthAlphabet];
        Span<WebpEncodeCode> codes = stackalloc WebpEncodeCode[LengthAlphabet];
        var reader = new LengthRuns(lengths);
        while (reader.MoveNext(out var run))
        {
            frequencies[run.Symbol]++;
        }

        WebpEncodePrefix.Build(frequencies, descriptionLengths, codes, MaximumLength);
        WriteCodeLengths(ref bits, descriptionLengths);
        var writer = new LengthRuns(lengths);
        while (writer.MoveNext(out var encoded))
        {
            var code = codes[encoded.Symbol];
            bits.Write(code.Bits, code.Length);
            bits.Write(encoded.Extra, encoded.ExtraBits);
        }
    }

    /// <summary>Writes the code-length tree, eliding its trailing unused entries.</summary>
    /// <param name="bits">The output or bit counter.</param>
    /// <param name="lengths">The code lengths indexed by symbol.</param>
    private static void WriteCodeLengths(scoped ref WebpEncodeBits bits, scoped ReadOnlySpan<byte> lengths)
    {
        var order = Order;
        var count = order.Length;
        while (count > MinimumLengths && lengths[order[count - 1]] == 0)
        {
            count--;
        }

        bits.Write(0, 1);
        bits.Write((uint)(count - MinimumLengths), CountBits);
        for (var index = 0; index < count; index++)
        {
            bits.Write(lengths[order[index]], LengthBits);
        }

        bits.Write(0, 1);
    }

    /// <summary>Enumerates RFC 9649 length run symbols without materializing them.</summary>
    private ref struct LengthRuns
    {
        /// <summary>The symbol for repeating a nonzero length.</summary>
        private const int Repeat = 16;

        /// <summary>The symbol for a short run of zero lengths.</summary>
        private const int ShortZeros = 17;

        /// <summary>The symbol for a long run of zero lengths.</summary>
        private const int LongZeros = 18;

        /// <summary>The minimum number of repeated lengths in a short run.</summary>
        private const int ShortRunMinimum = 3;

        /// <summary>The longest encodable nonzero repeat.</summary>
        private const int RepeatMaximum = 6;

        /// <summary>The number of extra bits in a nonzero repeat.</summary>
        private const int RepeatBits = 2;

        /// <summary>The first zero run requiring the long code.</summary>
        private const int LongRunMinimum = 11;

        /// <summary>The maximum zero run expressible by one code.</summary>
        private const int LongRunMaximum = 138;

        /// <summary>The number of extra bits describing a short zero run.</summary>
        private const int ShortZeroBits = 3;

        /// <summary>The number of extra bits describing a long zero run.</summary>
        private const int LongZeroBits = 7;

        /// <summary>The initial previous nonzero length specified for repeats.</summary>
        private const byte InitialPrevious = 8;

        /// <summary>The unwritten part of the code-length alphabet.</summary>
        private ReadOnlySpan<byte> _remaining;

        /// <summary>The last nonzero literal length.</summary>
        private byte _previous = InitialPrevious;

        /// <summary>Initializes a new instance of the <see cref="LengthRuns"/> struct.</summary>
        /// <param name="lengths">The code lengths in ascending symbol order.</param>
        internal LengthRuns(ReadOnlySpan<byte> lengths) => _remaining = lengths;

        /// <summary>Reads the next complete run or individual length.</summary>
        /// <param name="run">The literal or repeat symbol.</param>
        /// <returns>Whether a symbol was read.</returns>
        internal bool MoveNext(out WebpEncodeLengthRun run)
        {
            if (_remaining.IsEmpty)
            {
                run = default;
                return false;
            }

            var length = _remaining[0];
            run = length == 0 ? ReadZeros() : ReadNonzero(length);
            _remaining = _remaining[run.Count..];
            return true;
        }

        /// <summary>Compresses consecutive zero lengths using the longest applicable run code.</summary>
        /// <returns>The zero literal or run code.</returns>
        private readonly WebpEncodeLengthRun ReadZeros()
        {
            var count = Count(0, LongRunMaximum);
            if (count >= LongRunMinimum)
            {
                return new(LongZeros, (uint)(count - LongRunMinimum), LongZeroBits, count);
            }

            return count >= ShortRunMinimum
                ? new(ShortZeros, (uint)(count - ShortRunMinimum), ShortZeroBits, count)
                : new(0, 0, 0, 1);
        }

        /// <summary>Writes a repeat of the previous nonzero length whenever it saves literals.</summary>
        /// <param name="length">The next nonzero length.</param>
        /// <returns>The literal or repeated length.</returns>
        private WebpEncodeLengthRun ReadNonzero(byte length)
        {
            if (length == _previous)
            {
                var count = Count(length, RepeatMaximum);
                if (count >= ShortRunMinimum)
                {
                    return new(Repeat, (uint)(count - ShortRunMinimum), RepeatBits, count);
                }
            }

            _previous = length;
            return new(length, 0, 0, 1);
        }

        /// <summary>Counts a bounded run beginning at the current length.</summary>
        /// <param name="length">The length value being repeated.</param>
        /// <param name="maximum">The largest run representable by this symbol.</param>
        /// <returns>The number of adjacent lengths of that value.</returns>
        private readonly int Count(byte length, int maximum)
        {
            var end = Math.Min(maximum, _remaining.Length);
            var count = 1;
            while (count < end && _remaining[count] == length)
            {
                count++;
            }

            return count;
        }
    }
}
