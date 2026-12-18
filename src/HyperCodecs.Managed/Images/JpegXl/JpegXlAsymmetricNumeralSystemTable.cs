// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Maps a JPEG XL asymmetric numeral system state slot to its symbol and frequency rank.</summary>
internal sealed class JpegXlAsymmetricNumeralSystemTable : IJpegXlSymbolSource
{
    /// <summary>The width of an asymmetric numeral system state refill word.</summary>
    internal const int RefillBits = 16;

    /// <summary>The final state required after decoding an asymmetric numeral system stream.</summary>
    internal const uint FinalState = 0x13U << RefillBits;

    /// <summary>The largest number of alias buckets.</summary>
    private const int MaximumBuckets = 256;

    /// <summary>The symbol frequencies.</summary>
    private readonly int[] _frequencies;

    /// <summary>The mapping between overfull and underfull buckets.</summary>
    private readonly Alias[] _aliases;

    /// <summary>The least significant state bits within each bucket.</summary>
    private readonly int _bucketLog;

    /// <summary>The single symbol in a degenerate distribution, or -1.</summary>
    private readonly int _single;

    /// <summary>Initializes a new instance of the <see cref="JpegXlAsymmetricNumeralSystemTable"/> class.</summary>
    /// <param name="frequencies">The symbol frequencies.</param>
    /// <param name="aliases">The mapping between buckets.</param>
    /// <param name="bucketLog">The base-two logarithm of the bucket size.</param>
    /// <param name="single">The single symbol in a degenerate distribution, or -1.</param>
    private JpegXlAsymmetricNumeralSystemTable(int[] frequencies, Alias[] aliases, int bucketLog, int single)
    {
        _frequencies = frequencies;
        _aliases = aliases;
        _bucketLog = bucketLog;
        _single = single;
    }

    /// <summary>Builds the asymmetric numeral system alias table defined in ISO/IEC 18181-1:2024 Annex C.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="alphabetLog">The logarithm of the symbol alphabet.</param>
    /// <returns>The asymmetric numeral system distribution.</returns>
    internal static JpegXlAsymmetricNumeralSystemTable Read(ref JpegXlBits bits, int alphabetLog)
    {
        var frequencies = JpegXlAsymmetricNumeralSystemHistogram.Read(ref bits, 1 << alphabetLog);
        var single = frequencies.AsSpan().IndexOf(JpegXlAsymmetricNumeralSystemHistogram.Range);
        var bucketLog = JpegXlAsymmetricNumeralSystemHistogram.LogRange - alphabetLog;
        var aliases = single >= 0 ? Array.Empty<Alias>() : BuildAliases(frequencies, 1 << bucketLog);
        return new(frequencies, aliases, bucketLog, single);
    }

    /// <summary>Advances and renormalises the asymmetric numeral system state under ISO/IEC 18181-1:2024 clause C.3.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="state">The current asymmetric numeral system state.</param>
    /// <returns>The decoded token.</returns>
    internal int ReadSymbol(ref JpegXlBits bits, ref uint state)
    {
        if (_single >= 0)
        {
            return _single;
        }

        var slot = (int)(state & (JpegXlAsymmetricNumeralSystemHistogram.Range - 1));
        var bucket = slot >> _bucketLog;
        var position = slot & ((1 << _bucketLog) - 1);
        var (cutoff, alias, offset) = _aliases[bucket];
        var symbol = position < cutoff ? bucket : alias;
        var rank = position < cutoff ? position : position + offset;
        state = ((uint)_frequencies[symbol] * (state >> JpegXlAsymmetricNumeralSystemHistogram.LogRange)) + (uint)rank;
        if (state < (1U << RefillBits))
        {
            state = (state << RefillBits) | bits.Read(RefillBits);
        }

        return symbol;
    }

    /// <summary>Balances the alias table by giving spare slots to overfull symbols.</summary>
    /// <param name="frequencies">The symbol frequencies.</param>
    /// <param name="bucketSize">The number of state slots in each bucket.</param>
    /// <returns>The mapping across the buckets.</returns>
    private static Alias[] BuildAliases(ReadOnlySpan<int> frequencies, int bucketSize)
    {
        var aliases = new Alias[frequencies.Length];
        Span<int> cutoffs = stackalloc int[MaximumBuckets];
        frequencies.CopyTo(cutoffs);
        Span<int> underfull = stackalloc int[MaximumBuckets];
        Span<int> overfull = stackalloc int[MaximumBuckets];
        var underCount = 0;
        var overCount = 0;
        for (var index = 0; index < frequencies.Length; index++)
        {
            AddUnbalanced(index, cutoffs[index], bucketSize, underfull, overfull, ref underCount, ref overCount);
        }

        while (overCount > 0)
        {
            // The frequencies sum to the full range, so an overfull bucket implies an underfull one.
            underCount--;
            overCount--;
            var under = underfull[underCount];
            var over = overfull[overCount];
            cutoffs[over] -= bucketSize - cutoffs[under];

            // Annex C allows 32 to 256 buckets over 4096 slots. A cutoff is at most
            // 128, the alias is a byte, and the adjustment lies within ±4096.
            var cutoff = cutoffs[under];
            aliases[under] = new((byte)cutoff, (byte)over, (short)(cutoffs[over] - cutoff));
            AddUnbalanced(over, cutoffs[over], bucketSize, underfull, overfull, ref underCount, ref overCount);
        }

        for (var index = 0; index < aliases.Length; index++)
        {
            if (cutoffs[index] != bucketSize)
            {
                continue;
            }

            aliases[index] = new((byte)bucketSize, 0, 0);
        }

        return aliases;
    }

    /// <summary>Adds a bucket that still needs its capacity adjusted.</summary>
    /// <param name="index">The bucket symbol.</param>
    /// <param name="count">The number of slots it currently takes.</param>
    /// <param name="capacity">The number of slots it must take.</param>
    /// <param name="underfull">The pending buckets with unused slots.</param>
    /// <param name="overfull">The pending buckets needing spare slots.</param>
    /// <param name="underCount">The number of pending underfull buckets.</param>
    /// <param name="overCount">The number of pending overfull buckets.</param>
    private static void AddUnbalanced(
        int index,
        int count,
        int capacity,
        Span<int> underfull,
        Span<int> overfull,
        ref int underCount,
        ref int overCount)
    {
        if (count < capacity)
        {
            underfull[underCount] = index;
            underCount++;
        }
        else if (count > capacity)
        {
            overfull[overCount] = index;
            overCount++;
        }
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int IJpegXlSymbolSource.ReadSymbol(ref JpegXlBits bits, ref uint state) => ReadSymbol(ref bits, ref state);

    /// <summary>The symbol occupying the right-hand part of one asymmetric numeral system bucket.</summary>
    /// <param name="Cutoff">The number of slots belonging to the bucket's own symbol.</param>
    /// <param name="Symbol">The symbol taking the remaining slots.</param>
    /// <param name="Offset">The rank adjustment for slots after the cutoff.</param>
    private readonly record struct Alias(byte Cutoff, byte Symbol, short Offset);
}
