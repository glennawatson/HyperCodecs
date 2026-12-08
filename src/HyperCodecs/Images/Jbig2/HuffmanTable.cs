// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Jbig2;

/// <summary>A canonical Annex B table, ordered by prefix length and then by original line order.</summary>
internal readonly record struct HuffmanTable
{
    /// <summary>The maximum suffix width in Annex B.</summary>
    internal const int MaximumRangeBits = 32;

    /// <summary>The number of possible code lengths in a byte.</summary>
    private const int LengthSlots = byte.MaxValue + 1;

    /// <summary>The number of prefixes at each length.</summary>
    private readonly int[] _counts;

    /// <summary>The lines that have a prefix, in canonical order.</summary>
    private readonly HuffmanLine[] _ordered;

    /// <summary>The occupied number of prefix counts.</summary>
    private readonly int _countLength;

    /// <summary>The occupied number of ordered lines.</summary>
    private readonly int _lineCount;

    /// <summary>Initializes a new instance of the <see cref="HuffmanTable"/> struct.</summary>
    /// <param name="counts">The number of prefixes by length.</param>
    /// <param name="ordered">The usable lines in canonical order.</param>
    /// <param name="countLength">The populated histogram length.</param>
    /// <param name="lineCount">The populated ordered line count.</param>
    /// <param name="hasOutOfBand">Whether the table has a reachable out-of-band prefix.</param>
    private HuffmanTable(int[] counts, HuffmanLine[] ordered, int countLength, int lineCount, bool hasOutOfBand)
    {
        _counts = counts;
        _ordered = ordered;
        _countLength = countLength;
        _lineCount = lineCount;
        HasOutOfBand = hasOutOfBand;
    }

    /// <summary>Gets whether the table contains a reachable out-of-band code.</summary>
    internal bool HasOutOfBand { get; }

    /// <summary>Builds a permanent canonical table for the standard Annex B tables.</summary>
    /// <param name="lines">The table lines in their original assignment order.</param>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>The table, including the original order among tied lengths.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static HuffmanTable Create(ReadOnlySpan<HuffmanLine> lines, CancellationToken cancellationToken) =>
        Build(lines, pooled: false, cancellationToken);

    /// <summary>Builds a custom canonical table in page-owned rental storage.</summary>
    /// <param name="lines">The table lines in their original assignment order.</param>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>The custom table and its rentals.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static HuffmanTable Rent(ReadOnlySpan<HuffmanLine> lines, CancellationToken cancellationToken) =>
        Build(lines, pooled: true, cancellationToken);

    /// <summary>Reads a bounded Huffman suffix or header field without supplying virtual padding.</summary>
    /// <param name="reader">The Huffman bitstream.</param>
    /// <param name="count">The number of bits to read.</param>
    /// <returns>The unsigned field value.</returns>
    /// <exception cref="InvalidDataException">The requested bits are not present.</exception>
    internal static uint ReadBits(scoped ref MostSignificantBitReader reader, int count)
    {
        if (reader.BitsLeft < count)
        {
            throw new InvalidDataException("The JBIG2 Huffman stream is truncated.");
        }

        return reader.Read(count);
    }

    /// <summary>Finds a line in a stable, prefix-length-ordered canonical table.</summary>
    /// <param name="reader">The reader at the first bit of the prefix.</param>
    /// <param name="counts">The assigned prefixes at each length.</param>
    /// <param name="lines">The total number of assigned prefixes.</param>
    /// <returns>The selected line's canonical index.</returns>
    /// <exception cref="InvalidDataException">The prefix is unassigned.</exception>
    internal static int ReadCanonicalIndex(scoped ref MostSignificantBitReader reader, scoped ReadOnlySpan<int> counts, int lines)
    {
        uint residual = 0;
        var first = 0;
        for (var length = 1; length < counts.Length; length++)
        {
            residual = (residual << 1) | ReadBits(ref reader, 1);
            var count = (uint)counts[length];
            if (residual < count)
            {
                return first + (int)residual;
            }

            // The residual is relative to the next available prefix rather than the entire code.
            // Once it exceeds the remaining leaf count, no longer prefix can match.
            residual -= count;
            first += (int)count;
            if (residual >= (uint)(lines - first))
            {
                break;
            }
        }

        throw new InvalidDataException("The JBIG2 Huffman prefix is not assigned in this table.");
    }

    /// <summary>Computes the stable write positions and checks the available prefixes at each depth.</summary>
    /// <param name="counts">The number of lines at each length, including unused lines at zero.</param>
    /// <param name="positions">The next line index for each used length.</param>
    /// <returns>The number of assigned prefixes.</returns>
    /// <exception cref="InvalidDataException">A length requires more prefixes than are available.</exception>
    internal static int BuildPositions(ReadOnlySpan<int> counts, Span<int> positions)
    {
        var total = 0;
        var available = 1L;
        for (var length = 1; length < counts.Length; length++)
        {
            available = Math.Min(available << 1, int.MaxValue + 1L) - counts[length];
            if (available < 0)
            {
                throw new InvalidDataException("The JBIG2 Huffman prefix lengths oversubscribe the table.");
            }

            positions[length] = total;
            total += counts[length];
        }

        return total;
    }

    /// <summary>Reads a value from a field where out of band is not permitted.</summary>
    /// <param name="reader">The Huffman bitstream.</param>
    /// <returns>The decoded signed value.</returns>
    /// <exception cref="InvalidDataException">The field uses an out-of-band code.</exception>
    internal int ReadRequired(scoped ref MostSignificantBitReader reader) =>
        Read(ref reader) ?? throw new InvalidDataException("A required JBIG2 Huffman value was coded out of band.");

    /// <summary>Reads one canonical prefix and its suffix.</summary>
    /// <param name="reader">The Huffman bitstream.</param>
    /// <returns>The decoded value, or null for out of band.</returns>
    /// <exception cref="InvalidDataException">The prefix is unassigned.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int? Read(scoped ref MostSignificantBitReader reader) =>
        ReadValue(ref reader, _ordered[ReadCanonicalIndex(ref reader, _counts.AsSpan(0, _countLength), _lineCount)]);

    /// <summary>Returns the pooled arrays of a custom table after its last page use.</summary>
    internal void Release()
    {
        ArrayPool<int>.Shared.Return(_counts);
        ArrayPool<HuffmanLine>.Shared.Return(_ordered);
    }

    /// <summary>Writes a value using the canonical prefixes of a standard Annex B table.</summary>
    /// <param name="writer">The segment's Huffman writer.</param>
    /// <param name="value">The signed field value, or null for out of band.</param>
    /// <exception cref="ArgumentOutOfRangeException">The standard table cannot encode the value.</exception>
    internal void WriteStandard(scoped ref Jbig2HuffmanWriter writer, int? value)
    {
        uint code = 0;
        var length = 0;
        foreach (ref readonly var line in _ordered.AsSpan(0, _lineCount))
        {
            code <<= line.PrefixLength - length;
            length = line.PrefixLength;
            var suffix = FindSuffix(line, value);
            if (suffix >= 0 && (ulong)suffix < (1UL << line.RangeLength))
            {
                writer.Write(code, length);
                writer.Write((uint)suffix, line.RangeLength);
                return;
            }

            code++;
        }

        throw new ArgumentOutOfRangeException(nameof(value), value, "The JBIG2 Huffman table cannot encode this value.");
    }

    /// <summary>Builds canonical prefix buckets after validating their sizes.</summary>
    /// <param name="lines">The table lines in their original assignment order.</param>
    /// <param name="pooled">Whether the table's lifetime is bounded by one page.</param>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>The canonical table and its backing storage.</returns>
    private static HuffmanTable Build(ReadOnlySpan<HuffmanLine> lines, bool pooled, CancellationToken cancellationToken)
    {
        Span<int> histogram = stackalloc int[LengthSlots];
        histogram.Clear();
        var countLength = CountPrefixes(lines, histogram, cancellationToken) + 1;
        var counts = histogram[..countLength];
        Span<int> positions = stackalloc int[LengthSlots];
        var lineCount = BuildPositions(counts, positions);
        if (!pooled)
        {
            var permanent = new HuffmanLine[lineCount];
            var overflow = FillOrdered(lines, positions, permanent, cancellationToken);
            return new(counts.ToArray(), permanent, countLength, lineCount, overflow);
        }

        // Only cancellation can interrupt the fill, and a rental that is not returned to the pool is simply replaced later.
        var ordered = ArrayPool<HuffmanLine>.Shared.Rent(lineCount);
        var hasOutOfBand = FillOrdered(lines, positions, ordered, cancellationToken);
        var rental = ArrayPool<int>.Shared.Rent(countLength);
        counts.CopyTo(rental);
        return new(rental, ordered, countLength, lineCount, hasOutOfBand);
    }

    /// <summary>Collects assigned lines by prefix length while preserving ties in the input order.</summary>
    /// <param name="lines">The original table lines.</param>
    /// <param name="positions">The next output index for each prefix length.</param>
    /// <param name="ordered">The canonical destination.</param>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>Whether any reachable line signals an out-of-band value.</returns>
    private static bool FillOrdered(ReadOnlySpan<HuffmanLine> lines, Span<int> positions, Span<HuffmanLine> ordered, CancellationToken cancellationToken)
    {
        var hasOutOfBand = false;
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = line.PrefixLength;
            if (length == 0)
            {
                continue;
            }

            ordered[positions[length]] = line;
            positions[length]++;
            hasOutOfBand |= line.Kind == HuffmanLineKind.OutOfBand;
        }

        return hasOutOfBand;
    }

    /// <summary>Builds a length histogram for the assigned prefixes.</summary>
    /// <param name="lines">The lines to count.</param>
    /// <param name="histogram">The prefix counts, initially zero.</param>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>The largest assigned prefix length.</returns>
    /// <exception cref="InvalidDataException">A suffix length exceeds 32 bits.</exception>
    private static int CountPrefixes(ReadOnlySpan<HuffmanLine> lines, Span<int> histogram, CancellationToken cancellationToken)
    {
        var maximum = 0;
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (line.RangeLength > MaximumRangeBits)
            {
                throw new InvalidDataException("A JBIG2 Huffman range exceeds 32 bits.");
            }

            histogram[line.PrefixLength]++;
            maximum = Math.Max(maximum, line.PrefixLength);
        }

        return maximum;
    }

    /// <summary>Applies the suffix to the selected line's base and checks its signed range.</summary>
    /// <param name="reader">The reader positioned at the suffix.</param>
    /// <param name="line">The selected line.</param>
    /// <returns>An integer or the out-of-band signal.</returns>
    /// <exception cref="InvalidDataException">The suffix selects a value outside the signed range.</exception>
    private static int? ReadValue(scoped ref MostSignificantBitReader reader, HuffmanLine line)
    {
        if (line.Kind == HuffmanLineKind.OutOfBand)
        {
            return null;
        }

        var offset = ReadBits(ref reader, line.RangeLength);
        var value = line.Kind == HuffmanLineKind.LowerRange ? line.RangeBase - offset : line.RangeBase + offset;
        if (value is < int.MinValue or > int.MaxValue)
        {
            throw new InvalidDataException("A JBIG2 Huffman value exceeds its signed range.");
        }

        return (int)value;
    }

    /// <summary>Computes the candidate suffix for one range.</summary>
    /// <param name="line">The standard table line.</param>
    /// <param name="value">The requested signed value or out-of-band marker.</param>
    /// <returns>The suffix, or a negative value when the line does not match.</returns>
    private static long FindSuffix(in HuffmanLine line, int? value)
    {
        if (line.Kind == HuffmanLineKind.OutOfBand)
        {
            return value is null ? 0 : -1;
        }

        if (value is not { } number)
        {
            return -1;
        }

        return line.Kind == HuffmanLineKind.LowerRange ? line.RangeBase - number : number - line.RangeBase;
    }
}
