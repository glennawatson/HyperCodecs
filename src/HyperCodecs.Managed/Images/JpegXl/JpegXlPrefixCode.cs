// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegXl;

/// <summary>A canonical JPEG XL prefix code, as specified in Annex C.</summary>
internal sealed class JpegXlPrefixCode : IJpegXlSymbolSource
{
    /// <summary>The maximum symbol code length.</summary>
    private const int MaximumLength = 15;

    /// <summary>The symbol for repeating zero lengths.</summary>
    private const int RepeatZero = 17;

    /// <summary>The width of a fixed-length representation of three code lengths.</summary>
    private const int Three = 3;

    /// <summary>The width of a fixed-length representation of four code lengths.</summary>
    private const int Four = 4;

    /// <summary>The width of the longest length-length code.</summary>
    private const int MaximumLengthLength = 5;

    /// <summary>The count of codes at each length.</summary>
    private readonly int[] _counts;

    /// <summary>The symbols sorted by code length and symbol number.</summary>
    private readonly int[] _symbols;

    /// <summary>Initializes a new instance of the <see cref="JpegXlPrefixCode"/> class.</summary>
    /// <param name="counts">The counts by code length.</param>
    /// <param name="symbols">The symbols sorted by length and symbol number.</param>
    private JpegXlPrefixCode(int[] counts, int[] symbols)
    {
        _counts = counts;
        _symbols = symbols;
    }

    /// <summary>Gets the fixed sequence of the length-code length fields.</summary>
    private static ReadOnlySpan<byte> LengthOrder => [0x01, 0x02, 0x03, 0x04, 0x00, 0x05, 0x11, 0x06, 0x10, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];

    /// <summary>Reads a prefix distribution under ISO/IEC 18181-1:2024 clause C.2.4.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="alphabetSize">The allowed symbol count.</param>
    /// <returns>The prefix distribution.</returns>
    internal static JpegXlPrefixCode Read(ref JpegXlBits bits, int alphabetSize)
    {
        if (alphabetSize == 1)
        {
            return new([], [0]);
        }

        var mode = (int)bits.Read(JpegXlBits.Selector);
        return mode == 1 ? ReadSimple(ref bits, alphabetSize) : ReadComplex(ref bits, alphabetSize, mode);
    }

    /// <summary>Reads the next symbol using canonical prefix ordering.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The decoded symbol.</returns>
    internal int ReadSymbol(ref JpegXlBits bits)
    {
        if (_symbols.Length == 1)
        {
            return _symbols[0];
        }

        var match = 0;
        var first = 0;
        var start = 0;
        var length = 1;

        // A canonical code built by FromLengths is complete, so some length always matches.
        while (true)
        {
            match = (match << 1) | (int)bits.Read(1);
            var count = _counts[length];
            var offset = match - first;
            if ((uint)offset < (uint)count)
            {
                return _symbols[start + offset];
            }

            start += count;
            first = (first + count) << 1;
            length++;
        }
    }

    /// <summary>Reads a compact prefix code with at most four symbols.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="alphabetSize">The allowed symbol count.</param>
    /// <returns>The prefix distribution.</returns>
    /// <exception cref="InvalidDataException">The symbol list is invalid.</exception>
    private static JpegXlPrefixCode ReadSimple(ref JpegXlBits bits, int alphabetSize)
    {
        var count = (int)bits.Read(JpegXlBits.Selector) + 1;
        Span<int> symbols = stackalloc int[Four];
        var width = BitOperations.Log2((uint)(alphabetSize - 1)) + 1;
        for (var index = 0; index < count; index++)
        {
            var symbol = (int)bits.Read(width);
            if (symbol >= alphabetSize || symbols[..index].Contains(symbol))
            {
                throw new InvalidDataException("Invalid JPEG XL simple prefix alphabet.");
            }

            symbols[index] = symbol;
        }

        if (count == 1)
        {
            return new([], [symbols[0]]);
        }

        var lengths = new int[alphabetSize];
        ReadOnlySpan<byte> shape = count switch
        {
            JpegXlBits.Selector => [0x01, 0x01],
            Three => [0x01, 0x02, 0x02],
            _ => bits.Flag() ? [0x01, 0x02, 0x03, 0x03] : [0x02, 0x02, 0x02, 0x02],
        };
        for (var index = 0; index < count; index++)
        {
            lengths[symbols[index]] = shape[index];
        }

        return FromLengths(lengths, MaximumLength);
    }

    /// <summary>Reads a prefix distribution described by a compressed length table.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="alphabetSize">The allowed symbol count.</param>
    /// <param name="skip">The number of initial length-code entries to skip.</param>
    /// <returns>The prefix distribution.</returns>
    private static JpegXlPrefixCode ReadComplex(ref JpegXlBits bits, int alphabetSize, int skip)
    {
        Span<int> lengthCode = stackalloc int[RepeatZero + 1];
        lengthCode.Clear();
        var space = 1 << MaximumLengthLength;
        foreach (var symbol in LengthOrder[skip..])
        {
            if (space <= 0)
            {
                break;
            }

            var length = ReadLengthLength(ref bits);
            lengthCode[symbol] = length;
            space -= length == 0 ? 0 : 1 << (MaximumLengthLength - length);
        }

        var intermediate = FromLengths(lengthCode, MaximumLengthLength);
        var lengths = ReadLengths(ref bits, intermediate, alphabetSize);
        return FromLengths(lengths, MaximumLength);
    }

    /// <summary>Reads a length of the intermediate prefix code.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The length value.</returns>
    private static int ReadLengthLength(ref JpegXlBits bits) => bits.Read(JpegXlBits.Selector) switch
    {
        0 => 0,
        1 => Four,
        JpegXlBits.Selector => Three,
        _ => ReadExtendedLengthLength(ref bits),
    };

    /// <summary>Reads the longer branch of the intermediate prefix code.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The length value.</returns>
    private static int ReadExtendedLengthLength(ref JpegXlBits bits)
    {
        if (!bits.Flag())
        {
            return JpegXlBits.Selector;
        }

        return bits.Flag() ? MaximumLengthLength : 1;
    }

    /// <summary>Expands literal lengths and repeat codes.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="code">The code for lengths and repeats.</param>
    /// <param name="alphabetSize">The maximum number of lengths.</param>
    /// <returns>The lengths indexed by symbol.</returns>
    /// <exception cref="InvalidDataException">The expanded code does not describe a complete prefix tree.</exception>
    private static int[] ReadLengths(ref JpegXlBits bits, JpegXlPrefixCode code, int alphabetSize)
    {
        var lengths = new int[alphabetSize];
        var repeat = new LengthRepeat();
        var index = 0;
        var space = 1 << MaximumLength;
        while (index < lengths.Length && space > 0)
        {
            var (length, count) = repeat.Read(ref bits, code);
            if (count > lengths.Length - index)
            {
                throw new InvalidDataException("A JPEG XL prefix code repeat exceeds its alphabet.");
            }

            lengths.AsSpan(index, count).Fill(length);
            index += count;
            space -= length == 0 ? 0 : count << (MaximumLength - length);
        }

        if (space != 0)
        {
            throw new InvalidDataException("Incomplete JPEG XL prefix distribution.");
        }

        return lengths;
    }

    /// <summary>Builds a canonical code and validates its Kraft sum.</summary>
    /// <param name="lengths">The length indexed by symbol.</param>
    /// <param name="limit">The permitted code length.</param>
    /// <returns>The canonical code.</returns>
    /// <exception cref="InvalidDataException">The length set is empty, incomplete or oversubscribed.</exception>
    private static JpegXlPrefixCode FromLengths(ReadOnlySpan<int> lengths, int limit)
    {
        var counts = new int[limit + 1];
        var total = 0;
        var space = 1 << limit;
        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            var length = lengths[symbol];
            if (length == 0)
            {
                continue;
            }

            counts[length]++;
            total++;
            space -= 1 << (limit - length);
        }

        if (total == 0 || (total != 1 && space != 0))
        {
            throw new InvalidDataException("Invalid JPEG XL prefix distribution.");
        }

        var symbols = new int[total];
        var index = 0;
        for (var length = 1; length < counts.Length; length++)
        {
            for (var symbol = 0; symbol < lengths.Length; symbol++)
            {
                if (lengths[symbol] != length)
                {
                    continue;
                }

                symbols[index] = symbol;
                index++;
            }
        }

        return new(counts, symbols);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int IJpegXlSymbolSource.ReadSymbol(ref JpegXlBits bits, ref uint state) => ReadSymbol(ref bits);

    /// <summary>A run of one or more equal code lengths.</summary>
    /// <param name="Length">The repeated code length.</param>
    /// <param name="Count">The number of lengths in the run.</param>
    private readonly record struct Run(int Length, int Count);

    /// <summary>Tracks runs in the encoded prefix length table.</summary>
    private sealed class LengthRepeat
    {
        /// <summary>The symbol for repeating the most recent nonzero length.</summary>
        private const int RepeatPrevious = 16;

        /// <summary>The starting previous length for repeat operations.</summary>
        private const int InitialPrevious = 8;

        /// <summary>The latest nonzero literal length.</summary>
        private int _previous = InitialPrevious;

        /// <summary>The current repeated length.</summary>
        private int _repeated;

        /// <summary>The number of lengths in adjacent repeat operations.</summary>
        private int _count;

        /// <summary>Reads a literal length or the newly appended part of a repeat.</summary>
        /// <param name="bits">The entropy reader.</param>
        /// <param name="code">The code for lengths and repeats.</param>
        /// <returns>The next run of equal lengths.</returns>
        internal Run Read(ref JpegXlBits bits, JpegXlPrefixCode code)
        {
            var symbol = code.ReadSymbol(ref bits);
            if (symbol < RepeatPrevious)
            {
                _count = 0;
                _previous = symbol == 0 ? _previous : symbol;
                return new(symbol, 1);
            }

            var length = symbol == RepeatPrevious ? _previous : 0;
            var width = symbol == RepeatPrevious ? JpegXlBits.Selector : Three;
            var prior = length == _repeated ? _count : 0;
            _count = (prior == 0 ? 0 : (prior - JpegXlBits.Selector) << width) + (int)bits.Read(width) + Three;
            _repeated = length;
            return new(length, _count - prior);
        }
    }
}
