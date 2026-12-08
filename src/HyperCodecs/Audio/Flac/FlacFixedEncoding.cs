// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Flac;

/// <summary>Measures the fixed predictors and folds their residuals as defined in RFC 9639 §§9.2.5 and 9.2.7.</summary>
internal static class FlacFixedEncoding
{
    /// <summary>The largest fixed prediction order.</summary>
    internal const int MaximumOrder = 4;

    /// <summary>The greatest coded width whose fourth order difference always fits in 32 bits.</summary>
    private const int VectorDepth = 28;

    /// <summary>The width of the sign shift in a 32-bit sample.</summary>
    private const int SignShift = 31;

    /// <summary>The sample delay of the second preceding sample.</summary>
    private const int Second = 2;

    /// <summary>The sample delay of the third preceding sample.</summary>
    private const int Third = 3;

    /// <summary>The sample delay of the fourth preceding sample.</summary>
    private const int Fourth = 4;

    /// <summary>The center coefficient of the fourth order difference.</summary>
    private const int Center = 6;

    /// <summary>Summarizes the residual for one predictor, rejecting values the coded residual cannot represent.</summary>
    /// <param name="samples">One plane of original PCM.</param>
    /// <param name="order">The number of preceding values used by the predictor.</param>
    /// <param name="wasted">The shift of the known-zero low bits.</param>
    /// <param name="depth">The coded depth after zero bits are removed.</param>
    /// <returns>The folded magnitude sum and maximum.</returns>
    internal static FlacResidualStatistics Measure(ReadOnlySpan<int> samples, int order, int wasted, int depth)
    {
        var index = order;
        var (sum, maximum) = (order == 0 || depth <= VectorDepth) && Vector.IsHardwareAccelerated
            ? MeasureVectors(samples, order, wasted, ref index)
            : default;
        if (maximum == uint.MaxValue)
        {
            return new(-1, 0);
        }

        for (; index < samples.Length; index++)
        {
            var residual = Difference(samples, index, order, wasted);
            if (residual is <= int.MinValue or > int.MaxValue)
            {
                return new(-1, 0);
            }

            var folded = Fold((int)residual);
            sum += folded;
            maximum = Math.Max(maximum, folded);
        }

        return new(sum, maximum);
    }

    /// <summary>Computes a signed integer residual with sufficient range for all 32-bit PCM.</summary>
    /// <param name="samples">The PCM plane.</param>
    /// <param name="index">The sample to predict.</param>
    /// <param name="order">The fixed predictor's order.</param>
    /// <param name="wasted">The known-zero low bits to remove.</param>
    /// <returns>The signed residual before folding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long Difference(ReadOnlySpan<int> samples, int index, int order, int wasted)
    {
        var value = (long)(samples[index] >> wasted);
        return order switch
        {
            0 => value,
            1 => value - (samples[index - 1] >> wasted),
            Second => value - (Second * (long)(samples[index - 1] >> wasted)) + (samples[index - Second] >> wasted),
            Third => value - (Third * ((long)(samples[index - 1] >> wasted) - (samples[index - Second] >> wasted))) - (samples[index - Third] >> wasted),
            _ => value - (Fourth * ((long)(samples[index - 1] >> wasted) + (samples[index - Third] >> wasted)))
                + (Center * (long)(samples[index - Second] >> wasted)) + (samples[index - Fourth] >> wasted),
        };
    }

    /// <summary>Maps a signed residual to the unsigned Rice symbol.</summary>
    /// <param name="residual">The signed difference.</param>
    /// <returns>The folded magnitude.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Fold(int residual) => ((uint)residual << 1) ^ (uint)(residual >> SignShift);

    /// <summary>Accumulates contiguous groups of residuals using widened vector sums.</summary>
    /// <param name="samples">The PCM plane.</param>
    /// <param name="order">The fixed predictor's order.</param>
    /// <param name="wasted">The known-zero low bits to remove.</param>
    /// <param name="index">The initial sample index, advanced to the scalar tail.</param>
    /// <returns>The folded magnitude sum and maximum for the vector groups.</returns>
    private static FlacResidualStatistics MeasureVectors(ReadOnlySpan<int> samples, int order, int wasted, ref int index)
    {
        var sum = Vector<ulong>.Zero;
        var maximumFolded = Vector<uint>.Zero;
        var width = Vector<int>.Count;
        for (; index <= samples.Length - width; index += width)
        {
            var residual = DifferenceVector(samples, index, order, wasted);
            var folded = Vector.AsVectorUInt32((residual << 1) ^ (residual >> SignShift));
            Vector.Widen(folded, out var low, out var high);
            sum += low + high;
            maximumFolded = Vector.Max(maximumFolded, folded);
        }

        uint maximum = 0;
        for (var lane = 0; lane < width; lane++)
        {
            maximum = Math.Max(maximum, maximumFolded[lane]);
        }

        return new((long)Vector.Sum(sum), maximum);
    }

    /// <summary>Computes one vector of fixed differences for samples that fit in a 32-bit intermediate.</summary>
    /// <param name="samples">The PCM plane.</param>
    /// <param name="index">The first sample to predict.</param>
    /// <param name="order">The fixed predictor's order.</param>
    /// <param name="wasted">The known-zero low bits to remove.</param>
    /// <returns>The vector of signed residuals.</returns>
    private static Vector<int> DifferenceVector(ReadOnlySpan<int> samples, int index, int order, int wasted)
    {
        var value = new Vector<int>(samples[index..]) >> wasted;
        return order switch
        {
            0 => value,
            1 => value - (new Vector<int>(samples[(index - 1)..]) >> wasted),
            Second => value - (Second * (new Vector<int>(samples[(index - 1)..]) >> wasted)) + (new Vector<int>(samples[(index - Second)..]) >> wasted),
            Third => value - (Third * ((new Vector<int>(samples[(index - 1)..]) >> wasted) - (new Vector<int>(samples[(index - Second)..]) >> wasted)))
                - (new Vector<int>(samples[(index - Third)..]) >> wasted),
            _ => value - (Fourth * ((new Vector<int>(samples[(index - 1)..]) >> wasted) + (new Vector<int>(samples[(index - Third)..]) >> wasted)))
                + (Center * (new Vector<int>(samples[(index - Second)..]) >> wasted)) + (new Vector<int>(samples[(index - Fourth)..]) >> wasted),
        };
    }
}
