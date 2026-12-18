// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Reads the run-coded symbol identifier table of a Huffman text region.</summary>
internal static class HuffmanSymbolCodes
{
    /// <summary>The number of possible symbol code lengths, including zero for unassigned.</summary>
    internal const int LengthSlots = 32;

    /// <summary>The number of symbols kept in stack scratch before renting.</summary>
    internal const int StackSymbols = 128;

    /// <summary>The number of run codes listed in T.88 Table 29.</summary>
    private const int RunCodeCount = 35;

    /// <summary>The width of each announced run code length.</summary>
    private const int RunLengthBits = 4;

    /// <summary>The run repeating the last code length.</summary>
    private const int RepeatPrevious = 32;

    /// <summary>The short run of unused symbol lengths.</summary>
    private const int RepeatZeroShort = 33;

    /// <summary>The least number of symbols in a short run.</summary>
    private const int MinimumShortRun = 3;

    /// <summary>The least number of symbols in a long zero run.</summary>
    private const int MinimumLongRun = 11;

    /// <summary>The suffix width of the previous-length run.</summary>
    private const int PreviousRunBits = 2;

    /// <summary>The suffix width of the short zero run.</summary>
    private const int ShortZeroBits = 3;

    /// <summary>The suffix width of the long zero run.</summary>
    private const int LongZeroBits = 7;

    /// <summary>Decodes the symbol lengths, then aligns the stream at the start of the first text strip.</summary>
    /// <param name="reader">The text segment's Huffman bitstream.</param>
    /// <param name="counts">The destination for the prefix-length histogram.</param>
    /// <param name="symbols">The destination for the canonical symbol IDs, with room for all imported symbols.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The number of assigned symbol identifiers.</returns>
    /// <exception cref="InvalidDataException">A repeat exceeds the number of imported symbols or has no preceding length.</exception>
    internal static int Read(scoped ref MostSignificantBitReader reader, scoped Span<int> counts, scoped Span<int> symbols, CancellationToken cancellationToken)
    {
        Span<byte> lengths = stackalloc byte[RunCodeCount];
        for (var index = 0; index < RunCodeCount; index++)
        {
            lengths[index] = (byte)HuffmanTable.ReadBits(ref reader, RunLengthBits);
        }

        Span<int> runCounts = stackalloc int[1 << RunLengthBits];
        Span<int> runCodes = stackalloc int[RunCodeCount];
        var runLength = Arrange(lengths, runCounts, runCodes, cancellationToken);
        byte[]? rental = null;
        try
        {
            Span<byte> prefixes = symbols.Length <= StackSymbols ? stackalloc byte[symbols.Length] : (rental = ArrayPool<byte>.Shared.Rent(symbols.Length)).AsSpan(0, symbols.Length);
            ReadLengths(ref reader, runCounts, runCodes[..runLength], prefixes, cancellationToken);
            reader.Align();
            return Arrange(prefixes, counts, symbols, cancellationToken);
        }
        finally
        {
            if (rental is not null)
            {
                ArrayPool<byte>.Shared.Return(rental);
            }
        }
    }

    /// <summary>Decodes runs into the length of each symbol's canonical prefix.</summary>
    /// <param name="reader">The Huffman bitstream.</param>
    /// <param name="counts">The length histogram of the run prefixes.</param>
    /// <param name="codes">The run codes ordered by their prefixes.</param>
    /// <param name="lengths">The destination prefix lengths in symbol order.</param>
    /// <param name="cancellationToken">Cancels decoding the length runs.</param>
    /// <exception cref="InvalidDataException">A repeat extends past the imported symbols.</exception>
    private static void ReadLengths(
        scoped ref MostSignificantBitReader reader,
        scoped ReadOnlySpan<int> counts,
        scoped ReadOnlySpan<int> codes,
        scoped Span<byte> lengths,
        CancellationToken cancellationToken)
    {
        byte previous = 0;
        for (var offset = 0; offset < lengths.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var code = codes[HuffmanTable.ReadCanonicalIndex(ref reader, counts, codes.Length)];
            var run = ReadRun(ref reader, code, offset, previous);
            if (run.Count > lengths.Length - offset)
            {
                throw new InvalidDataException("A JBIG2 symbol code-length run exceeds the imported symbols.");
            }

            lengths.Slice(offset, run.Count).Fill(run.Length);
            offset += run.Count;
            previous = run.Length;
        }
    }

    /// <summary>Orders assigned run or symbol identifiers by prefix length, preserving ties.</summary>
    /// <param name="lengths">The code lengths in identifier order.</param>
    /// <param name="counts">The destination for the length histogram.</param>
    /// <param name="ordered">The destination identifiers in canonical order.</param>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>The number of assigned prefixes.</returns>
    private static int Arrange(ReadOnlySpan<byte> lengths, Span<int> counts, Span<int> ordered, CancellationToken cancellationToken)
    {
        counts.Clear();
        foreach (var length in lengths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            counts[length]++;
        }

        Span<int> positions = stackalloc int[LengthSlots];
        var count = HuffmanTable.BuildPositions(counts, positions);
        for (var identifier = 0; identifier < lengths.Length; identifier++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = lengths[identifier];
            if (length == 0)
            {
                continue;
            }

            ordered[positions[length]] = identifier;
            positions[length]++;
        }

        return count;
    }

    /// <summary>Converts a decoded run code to a symbol length and a repeat count.</summary>
    /// <param name="reader">The stream at the repeat-count suffix.</param>
    /// <param name="code">The decoded run code.</param>
    /// <param name="offset">The index of the first symbol in the run.</param>
    /// <param name="previous">The preceding code length.</param>
    /// <returns>The run to append.</returns>
    /// <exception cref="InvalidDataException">The first run tries to copy an undefined length.</exception>
    private static LengthRun ReadRun(scoped ref MostSignificantBitReader reader, int code, int offset, byte previous)
    {
        if (code == RepeatPrevious && offset == 0)
        {
            throw new InvalidDataException("The first JBIG2 symbol code-length run repeats a missing previous length.");
        }

        return code switch
        {
            < RepeatPrevious => new((byte)code, 1),
            RepeatPrevious => new(previous, MinimumShortRun + (int)HuffmanTable.ReadBits(ref reader, PreviousRunBits)),
            RepeatZeroShort => new(0, MinimumShortRun + (int)HuffmanTable.ReadBits(ref reader, ShortZeroBits)),
            _ => new(0, MinimumLongRun + (int)HuffmanTable.ReadBits(ref reader, LongZeroBits)),
        };
    }

    /// <summary>A run of symbols with the same prefix length.</summary>
    /// <param name="Length">The prefix length.</param>
    /// <param name="Count">The number of symbols using that length.</param>
    private readonly record struct LengthRun(byte Length, int Count);
}
