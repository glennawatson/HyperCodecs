// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Webp;

/// <summary>Reads simple and normal prefix code descriptions from a VP8L image.</summary>
internal static class WebpCodeLengths
{
    /// <summary>The bit width of an explicit simple symbol.</summary>
    private const int SymbolBits = 8;

    /// <summary>The starting value of a repeat before a nonzero code length.</summary>
    private const byte InitialRepeatLength = 8;

    /// <summary>The minimum number of code-length codes described in a normal prefix code.</summary>
    private const int MinimumLengthCodes = 4;

    /// <summary>The number of bits used to extend the code-length code count.</summary>
    private const int LengthCountBits = 4;

    /// <summary>The number of bits per explicit length of a code-length code.</summary>
    private const int LengthBits = 3;

    /// <summary>The number of symbols for describing code lengths.</summary>
    private const int LengthAlphabetSize = 19;

    /// <summary>Branch storage covering every tree in the code-length alphabet.</summary>
    private const int LengthTreeStorage = LengthAlphabetSize * 2;

    /// <summary>The symbol that repeats the last nonzero length.</summary>
    private const int RepeatLast = 16;

    /// <summary>The symbol for a short run of zero lengths.</summary>
    private const int ShortZeroRun = 17;

    /// <summary>The minimum length of a short repeat.</summary>
    private const int ShortRepeatMinimum = 3;

    /// <summary>The minimum length of a long zero run.</summary>
    private const int LongRepeatMinimum = 11;

    /// <summary>The number of extra bits for a repeated nonzero value.</summary>
    private const int NonZeroRepeatBits = 2;

    /// <summary>The number of extra bits for a short run of zeros.</summary>
    private const int ShortZeroBits = 3;

    /// <summary>The number of extra bits for a long run of zeros.</summary>
    private const int LongZeroBits = 7;

    /// <summary>The minimum number of bits in an explicit symbol count.</summary>
    private const int MinimumSymbolCountBits = 2;

    /// <summary>The number of bits for the explicit symbol count width.</summary>
    private const int SymbolCountWidthBits = 3;

    /// <summary>The minimum explicitly coded symbol limit.</summary>
    private const int MinimumSymbolCount = 2;

    /// <summary>The largest alphabet to store on the stack.</summary>
    private const int StackAlphabetSize = 512;

    /// <summary>Gets the RFC 9649 order of the code-length alphabet.</summary>
    private static ReadOnlySpan<byte> LengthCodeOrder =>
        [0x11, 0x12, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x10, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];

    /// <summary>Reads and builds a single tree.</summary>
    /// <param name="bits">The bitstream holding the tree description.</param>
    /// <param name="trees">The prefix tree storage.</param>
    /// <param name="alphabetSize">The number of symbols allowed in the tree.</param>
    /// <returns>The tree root.</returns>
    internal static int Read(scoped ref WebpBits bits, scoped ref WebpPrefixTrees trees, int alphabetSize)
    {
        byte[]? storage = null;
        try
        {
            Span<byte> lengths = alphabetSize <= StackAlphabetSize
                ? stackalloc byte[alphabetSize]
                : (storage = ArrayPool<byte>.Shared.Rent(alphabetSize)).AsSpan(0, alphabetSize);
            lengths.Clear();
            if (bits.Read(1) == 0)
            {
                ReadNormal(ref bits, lengths);
            }
            else
            {
                ReadSimple(ref bits, lengths);
            }

            return trees.Add(lengths);
        }
        finally
        {
            if (storage is not null)
            {
                ArrayPool<byte>.Shared.Return(storage);
            }
        }
    }

    /// <summary>Reads a description with one or two literal symbols.</summary>
    /// <param name="bits">The bitstream.</param>
    /// <param name="lengths">The code lengths by symbol.</param>
    private static void ReadSimple(scoped ref WebpBits bits, scoped Span<byte> lengths)
    {
        var hasSecond = bits.Read(1) != 0;
        var symbolBits = bits.Read(1) == 0 ? 1 : SymbolBits;
        var first = bits.Read(symbolBits);
        SetSimpleSymbol(lengths, first);
        if (hasSecond)
        {
            SetSimpleSymbol(lengths, bits.Read(SymbolBits));
        }
    }

    /// <summary>Marks a simple symbol used after checking the alphabet bounds.</summary>
    /// <param name="lengths">The code lengths by symbol.</param>
    /// <param name="symbol">The symbol to include.</param>
    /// <exception cref="InvalidDataException">The symbol lies outside the tree's alphabet.</exception>
    private static void SetSimpleSymbol(Span<byte> lengths, int symbol)
    {
        if (symbol >= lengths.Length)
        {
            throw new InvalidDataException("WebP prefix symbol is outside its alphabet.");
        }

        lengths[symbol] = 1;
    }

    /// <summary>Reads a tree whose code lengths are themselves prefix coded.</summary>
    /// <param name="bits">The bitstream.</param>
    /// <param name="lengths">The code lengths by symbol.</param>
    private static void ReadNormal(scoped ref WebpBits bits, scoped Span<byte> lengths)
    {
        Span<byte> lengthCodes = stackalloc byte[LengthAlphabetSize];
        lengthCodes.Clear();
        var lengthCount = MinimumLengthCodes + bits.Read(LengthCountBits);
        for (var index = 0; index < lengthCount; index++)
        {
            lengthCodes[LengthCodeOrder[index]] = (byte)bits.Read(LengthBits);
        }

        var lengthTrees = new WebpPrefixTrees(LengthTreeStorage);
        try
        {
            var root = lengthTrees.Add(lengthCodes);
            var limit = ReadSymbolLimit(ref bits, lengths.Length);
            ReadRuns(ref bits, ref lengthTrees, root, lengths, limit);
        }
        finally
        {
            lengthTrees.Dispose();
        }
    }

    /// <summary>Reads the number of coded length symbols if explicitly limited.</summary>
    /// <param name="bits">The bitstream.</param>
    /// <param name="alphabetSize">The size of the destination alphabet.</param>
    /// <returns>The limit on coded symbols.</returns>
    /// <exception cref="InvalidDataException">The requested number of symbols exceeds the alphabet.</exception>
    private static int ReadSymbolLimit(scoped ref WebpBits bits, int alphabetSize)
    {
        if (bits.Read(1) == 0)
        {
            return alphabetSize;
        }

        var countBits = MinimumSymbolCountBits + (bits.Read(SymbolCountWidthBits) << 1);
        var limit = MinimumSymbolCount + bits.Read(countBits);
        return limit <= alphabetSize ? limit : throw new InvalidDataException("WebP prefix length count exceeds its alphabet.");
    }

    /// <summary>Expands the literals and runs into the output alphabet.</summary>
    /// <param name="bits">The bitstream.</param>
    /// <param name="trees">The tree for length symbols.</param>
    /// <param name="root">The length tree root.</param>
    /// <param name="lengths">The code lengths by symbol.</param>
    /// <param name="limit">The maximum number of encoded symbols to read.</param>
    private static void ReadRuns(scoped ref WebpBits bits, scoped ref WebpPrefixTrees trees, int root, scoped Span<byte> lengths, int limit)
    {
        var previous = InitialRepeatLength;
        var position = 0;
        for (var index = 0; index < limit && position < lengths.Length; index++)
        {
            var code = trees.Read(ref bits, root);
            position += ReadLength(ref bits, code, lengths[position..], ref previous);
        }
    }

    /// <summary>Writes one literal length or one run.</summary>
    /// <param name="bits">The bitstream holding any run length bits.</param>
    /// <param name="code">The decoded code-length symbol.</param>
    /// <param name="remaining">The remaining output alphabet.</param>
    /// <param name="previous">The most recent nonzero length.</param>
    /// <returns>The number of lengths written.</returns>
    /// <exception cref="InvalidDataException">A run extends past the end of the alphabet.</exception>
    private static int ReadLength(scoped ref WebpBits bits, int code, scoped Span<byte> remaining, ref byte previous)
    {
        if (code <= WebpPrefixTrees.MaximumLength)
        {
            remaining[0] = (byte)code;
            if (code != 0)
            {
                previous = (byte)code;
            }

            return 1;
        }

        var run = code switch
        {
            RepeatLast => ShortRepeatMinimum + bits.Read(NonZeroRepeatBits),
            ShortZeroRun => ShortRepeatMinimum + bits.Read(ShortZeroBits),
            _ => LongRepeatMinimum + bits.Read(LongZeroBits),
        };
        if (run > remaining.Length)
        {
            throw new InvalidDataException("WebP prefix length run exceeds its alphabet.");
        }

        remaining[..run].Fill(code == RepeatLast ? previous : (byte)0);
        return run;
    }
}
