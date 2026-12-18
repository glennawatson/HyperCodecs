// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Decodes prefix- or ANS-coded Modular integers and distance-one LZ77 runs.</summary>
internal sealed class JpegXlEntropy
{
    /// <summary>The largest prefix token alphabet, expressed as a log.</summary>
    private const int AlphabetLog = 15;

    /// <summary>The maximum number of clusters in a simple context map.</summary>
    private const int MaximumClusters = 8;

    /// <summary>The mapping from contexts to prefix distributions.</summary>
    private readonly int[] _clusters;

    /// <summary>The distributions and associated hybrid integer configurations.</summary>
    private readonly Distribution[] _distributions;

    /// <summary>The optional LZ77 run coding.</summary>
    private readonly JpegXlRunCode _runs;

    /// <summary>Whether decoding uses an asymmetric numeral system state.</summary>
    private readonly bool _usesAsymmetricNumeralSystem;

    /// <summary>The previous decoded literal, or zero before the first one.</summary>
    private uint _previous;

    /// <summary>The number of pending copies of the previous literal.</summary>
    private ulong _copies;

    /// <summary>The running entropy state.</summary>
    private uint _state = JpegXlAsymmetricNumeralSystemTable.FinalState;

    /// <summary>Initializes a new instance of the <see cref="JpegXlEntropy"/> class.</summary>
    /// <param name="clusters">The map from contexts to distributions.</param>
    /// <param name="distributions">The prefix distributions.</param>
    /// <param name="runs">The LZ77 run settings.</param>
    /// <param name="usesAsymmetricNumeralSystem">Whether decoding uses an asymmetric numeral system state.</param>
    private JpegXlEntropy(int[] clusters, Distribution[] distributions, JpegXlRunCode runs, bool usesAsymmetricNumeralSystem)
    {
        _clusters = clusters;
        _distributions = distributions;
        _runs = runs;
        _usesAsymmetricNumeralSystem = usesAsymmetricNumeralSystem;
    }

    /// <summary>Gets whether the stream ends without a pending run.</summary>
    internal bool AtEnd => _copies == 0 && _state == JpegXlAsymmetricNumeralSystemTable.FinalState;

    /// <summary>Reads the prefix distributions and context map.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="contexts">The expected number of literal contexts.</param>
    /// <param name="allowRuns">Whether LZ77 coding is supported here.</param>
    /// <returns>The configured entropy decoder.</returns>
    internal static JpegXlEntropy Read(ref JpegXlBits bits, int contexts, bool allowRuns)
    {
        var runs = JpegXlRunCode.Read(ref bits);
        JpegXlHeader.RequireSupported(allowRuns || !runs.Enabled, "LZ77 in Modular tree");
        var clusters = ReadClusters(ref bits, contexts + (runs.Enabled ? 1 : 0), out var clusterCount);
        var prefix = bits.Flag();
        var distributions = ReadDistributions(ref bits, clusterCount, prefix);
        return new(clusters, distributions, runs, !prefix);
    }

    /// <summary>Reads the initial entropy state at the start of the actual coded data.</summary>
    /// <param name="bits">The entropy reader.</param>
    internal void Start(ref JpegXlBits bits)
    {
        const int StateBits = 32;
        _state = _usesAsymmetricNumeralSystem ? bits.Read(StateBits) : JpegXlAsymmetricNumeralSystemTable.FinalState;
    }

    /// <summary>Reads one decoded unsigned integer as specified by ISO/IEC 18181-1:2024 clause C.3.3.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="context">The context for the next integer.</param>
    /// <returns>The decoded integer.</returns>
    internal uint ReadValue(ref JpegXlBits bits, int context)
    {
        if (_copies != 0)
        {
            _copies--;
            return _previous;
        }

        ref readonly var distribution = ref _distributions[_clusters[context]];
        var token = ReadToken(ref bits, in distribution);
        if (_runs.Enabled && token >= _runs.Threshold)
        {
            ReadRun(ref bits, token);
            return _previous;
        }

        _previous = distribution.Configuration.Expand(ref bits, token);
        return _previous;
    }

    /// <summary>Reads the simple context map defined by ISO/IEC 18181-1:2024 clause C.2.2.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="contexts">The number of context identifiers.</param>
    /// <param name="clusterCount">The number of distributions in the map.</param>
    /// <returns>The distribution number for each context.</returns>
    /// <exception cref="InvalidDataException">A group index is skipped.</exception>
    private static int[] ReadClusters(ref JpegXlBits bits, int contexts, out int clusterCount)
    {
        var clusters = new int[contexts];
        if (contexts == 1)
        {
            clusterCount = 1;
            return clusters;
        }

        JpegXlHeader.RequireSupported(bits.Flag(), "compressed entropy context maps");
        var count = (int)bits.Read(JpegXlBits.Selector);
        var present = 0U;
        for (var index = 0; index < clusters.Length; index++)
        {
            clusters[index] = (int)bits.Read(count);
            present |= 1U << clusters[index];
        }

        if ((present & (present + 1)) != 0)
        {
            throw new InvalidDataException("The JPEG XL context map skips a distribution.");
        }

        clusterCount = BitOperations.Log2(present) + 1;
        return clusters;
    }

    /// <summary>Reads the hybrid configurations and the selected entropy distributions.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="count">The number of distributions.</param>
    /// <param name="prefix">Whether the distributions are prefix codes or asymmetric numeral system tables.</param>
    /// <returns>The distributions indexed by cluster.</returns>
    private static Distribution[] ReadDistributions(ref JpegXlBits bits, int count, bool prefix)
    {
        const int AsymmetricNumeralSystemAlphabetBase = 5;
        var alphabetLog = prefix ? AlphabetLog : AsymmetricNumeralSystemAlphabetBase + (int)bits.Read(JpegXlBits.Selector);
        Span<JpegXlHybridInteger> configurations = stackalloc JpegXlHybridInteger[MaximumClusters];
        for (var index = 0; index < count; index++)
        {
            configurations[index] = JpegXlHybridInteger.Read(ref bits, alphabetLog);
        }

        return prefix
            ? ReadPrefixDistributions(ref bits, configurations[..count])
            : ReadAsymmetricNumeralSystemDistributions(ref bits, configurations[..count], alphabetLog);
    }

    /// <summary>Reads the alphabet sizes followed by the prefix codes.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="configurations">The hybrid integer configuration of each distribution.</param>
    /// <returns>The distributions indexed by cluster.</returns>
    /// <exception cref="InvalidDataException">A distribution exceeds the permitted prefix alphabet size.</exception>
    private static Distribution[] ReadPrefixDistributions(ref JpegXlBits bits, scoped ReadOnlySpan<JpegXlHybridInteger> configurations)
    {
        const int AlphabetSizeBits = 4;
        Span<int> sizes = stackalloc int[MaximumClusters];
        for (var index = 0; index < configurations.Length; index++)
        {
            var size = 1;
            if (bits.Flag())
            {
                var exponent = (int)bits.Read(AlphabetSizeBits);
                size += (1 << exponent) + (int)bits.Read(exponent);
            }

            if (size > (1 << AlphabetLog))
            {
                throw new InvalidDataException("Invalid JPEG XL prefix alphabet size.");
            }

            sizes[index] = size;
        }

        var result = new Distribution[configurations.Length];
        for (var index = 0; index < configurations.Length; index++)
        {
            result[index] = new(JpegXlPrefixCode.Read(ref bits, sizes[index]), configurations[index]);
        }

        return result;
    }

    /// <summary>Reads one asymmetric numeral system table for each configured distribution.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="configurations">The hybrid integer configuration of each distribution.</param>
    /// <param name="alphabetLog">The logarithm of the token alphabet.</param>
    /// <returns>The distributions indexed by cluster.</returns>
    private static Distribution[] ReadAsymmetricNumeralSystemDistributions(ref JpegXlBits bits, scoped ReadOnlySpan<JpegXlHybridInteger> configurations, int alphabetLog)
    {
        var result = new Distribution[configurations.Length];
        for (var index = 0; index < configurations.Length; index++)
        {
            result[index] = new(JpegXlAsymmetricNumeralSystemTable.Read(ref bits, alphabetLog), configurations[index]);
        }

        return result;
    }

    /// <summary>Reads the length and requires the supported distance-one LZ77 form.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="token">The run token.</param>
    private void ReadRun(ref JpegXlBits bits, int token)
    {
        var extra = _runs.Configuration.Expand(ref bits, token - _runs.Threshold);
        ref readonly var distribution = ref _distributions[_clusters[^1]];
        const int DistanceOneToken = 1;
        var distance = distribution.Configuration.Expand(ref bits, ReadToken(ref bits, in distribution));
        JpegXlHeader.RequireSupported(distance == DistanceOneToken, "LZ77 distances other than one");
        _copies = extra + (ulong)(_runs.Minimum - 1);
    }

    /// <summary>Reads a token using the selected distribution.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="distribution">The token distribution.</param>
    /// <returns>The decoded token.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ReadToken(ref JpegXlBits bits, in Distribution distribution) => distribution.Source.ReadSymbol(ref bits, ref _state);

    /// <summary>An entropy distribution and the hybrid coding of its tokens.</summary>
    /// <param name="Source">The prefix code or asymmetric numeral system table that decodes the tokens.</param>
    /// <param name="Configuration">The token expansion settings.</param>
    private readonly record struct Distribution(IJpegXlSymbolSource Source, JpegXlHybridInteger Configuration);
}
