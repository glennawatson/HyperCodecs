// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Webp;

/// <summary>The scalar VP8 edge filter arithmetic specified by RFC 6386 §§15.2–15.3.</summary>
internal static class Vp8LoopFilterKernel
{
    /// <summary>The weight of the center difference before rounding.</summary>
    internal const int CenterWeight = 3;

    /// <summary>The signed clamp bias added before adjusting the before-edge sample.</summary>
    internal const int BeforeBias = 3;

    /// <summary>The signed clamp bias added before adjusting the after-edge sample.</summary>
    internal const int AfterBias = 4;

    /// <summary>The scale reduction for the simple adjustment.</summary>
    internal const int NarrowShift = 3;

    /// <summary>The number of samples per side inspected by the normal kernel.</summary>
    private const int NormalSupport = 4;

    /// <summary>The weight of the adjacent pair in the wide filter.</summary>
    private const int WideCenter = 27;

    /// <summary>The weight of the first outer pair in the wide filter.</summary>
    private const int WideMiddle = 18;

    /// <summary>The weight of the second outer pair in the wide filter.</summary>
    private const int WideOuter = 9;

    /// <summary>The rounding bias for wide adjustments.</summary>
    private const int WideBias = 63;

    /// <summary>The scale reduction for wide adjustments.</summary>
    private const int WideShift = 7;

    /// <summary>Filters a luma edge using the simple two-sample adjustment.</summary>
    /// <param name="pixels">The reconstructed luma plane.</param>
    /// <param name="edge">The edge geometry and orientation.</param>
    /// <param name="limit">The edge difference threshold.</param>
    internal static void Simple(Span<byte> pixels, Vp8FilterEdge edge, int limit)
    {
        var edgePosition = edge.Start;
        for (var index = 0; index < edge.Length; index++)
        {
            var taps = ReadTaps(pixels, edgePosition, edge.Across);
            if (EdgeScore(taps) <= limit)
            {
                _ = AdjustNarrow(pixels, edgePosition, edge.Across, taps, includeOuter: true);
            }

            edgePosition += edge.Along;
        }
    }

    /// <summary>Filters a luma or chroma edge with the normal VP8 kernel.</summary>
    /// <param name="pixels">The reconstructed component plane.</param>
    /// <param name="edge">The edge geometry and orientation.</param>
    /// <param name="limits">The edge, interior and variance thresholds.</param>
    /// <param name="macroblock">Whether the edge lies between macroblocks.</param>
    internal static void Normal(Span<byte> pixels, Vp8FilterEdge edge, Vp8LoopFilterLimits limits, bool macroblock)
    {
        var edgePosition = edge.Start;
        var limit = macroblock ? limits.MacroEdge : limits.SubblockEdge;
        for (var index = 0; index < edge.Length; index++)
        {
            var taps = ReadTaps(pixels, edgePosition, edge.Across);
            if (EdgeScore(taps) <= limit && SmoothInterior(pixels, edgePosition, edge.Across, limits.Interior))
            {
                FilterNormalSegment(pixels, edgePosition, edge.Across, taps, limits.Variance, macroblock);
            }

            edgePosition += edge.Along;
        }
    }

    /// <summary>Loads the two closest samples on each side of an edge.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="edgeSampleIndex">The closest sample after the edge.</param>
    /// <param name="step">The distance between samples across the edge.</param>
    /// <returns>The central four samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vp8FilterTaps ReadTaps(ReadOnlySpan<byte> pixels, int edgeSampleIndex, int step) =>
        new(pixels[edgeSampleIndex - step - step], pixels[edgeSampleIndex - step], pixels[edgeSampleIndex], pixels[edgeSampleIndex + step]);

    /// <summary>Calculates the edge score shared by both filter types.</summary>
    /// <param name="taps">The central samples.</param>
    /// <returns>The difference score, in sample units.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int EdgeScore(Vp8FilterTaps taps) =>
        (Math.Abs(taps.ClosestBefore - taps.ClosestAfter) << 1) + (Math.Abs(taps.SecondBefore - taps.SecondAfter) >> 1);

    /// <summary>Checks the three adjacent differences on each side of the normal filter window.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="edgeSampleIndex">The closest sample after the edge.</param>
    /// <param name="step">The distance between samples across the edge.</param>
    /// <param name="interior">The allowed interior difference.</param>
    /// <returns>Whether all six differences pass the interior threshold.</returns>
    private static bool SmoothInterior(ReadOnlySpan<byte> pixels, int edgeSampleIndex, int step, int interior)
    {
        for (var distance = 1; distance < NormalSupport; distance++)
        {
            var before = edgeSampleIndex - (distance * step);
            var after = edgeSampleIndex + (distance * step);
            if (Math.Abs(pixels[before] - pixels[before - step]) > interior
                || Math.Abs(pixels[after] - pixels[after - step]) > interior)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Uses the wide, narrow or subblock adjustment according to edge variance.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="edgeSampleIndex">The closest sample after the edge.</param>
    /// <param name="step">The distance between samples across the edge.</param>
    /// <param name="taps">The central four samples.</param>
    /// <param name="variance">The high-edge-variance threshold.</param>
    /// <param name="macroblock">Whether this edge lies between macroblocks.</param>
    private static void FilterNormalSegment(Span<byte> pixels, int edgeSampleIndex, int step, Vp8FilterTaps taps, int variance, bool macroblock)
    {
        var high = Math.Abs(taps.SecondBefore - taps.ClosestBefore) > variance || Math.Abs(taps.SecondAfter - taps.ClosestAfter) > variance;
        if (high)
        {
            _ = AdjustNarrow(pixels, edgeSampleIndex, step, taps, includeOuter: true);
            return;
        }

        if (macroblock)
        {
            AdjustWide(pixels, edgeSampleIndex, step, taps);
            return;
        }

        var outer = (AdjustNarrow(pixels, edgeSampleIndex, step, taps, includeOuter: false) + 1) >> 1;
        AdjustPair(pixels, edgeSampleIndex - step - step, edgeSampleIndex + step, outer);
    }

    /// <summary>Adjusts the nearest pair and returns the rounded change to the after-edge sample.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="edgeSampleIndex">The closest sample after the edge.</param>
    /// <param name="step">The distance between samples across the edge.</param>
    /// <param name="taps">The central four samples.</param>
    /// <param name="includeOuter">Whether the second pair contributes to the correction.</param>
    /// <returns>The after-edge change needed by the low-variance subblock filter.</returns>
    private static int AdjustNarrow(Span<byte> pixels, int edgeSampleIndex, int step, Vp8FilterTaps taps, bool includeOuter)
    {
        var value = Correction(taps, includeOuter);
        var after = ClampSigned(value + AfterBias) >> NarrowShift;
        var before = ClampSigned(value + BeforeBias) >> NarrowShift;
        pixels[edgeSampleIndex] = Vp8Inverse.Clip(taps.ClosestAfter - after);
        pixels[edgeSampleIndex - step] = Vp8Inverse.Clip(taps.ClosestBefore + before);
        return after;
    }

    /// <summary>Applies the six-sample adjustment at a smooth macroblock boundary.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="edgeSampleIndex">The closest sample after the edge.</param>
    /// <param name="step">The distance between samples across the edge.</param>
    /// <param name="taps">The central four samples.</param>
    private static void AdjustWide(Span<byte> pixels, int edgeSampleIndex, int step, Vp8FilterTaps taps)
    {
        var value = Correction(taps, includeOuter: true);
        AdjustPair(pixels, edgeSampleIndex - step, edgeSampleIndex, ((WideCenter * value) + WideBias) >> WideShift);
        AdjustPair(pixels, edgeSampleIndex - step - step, edgeSampleIndex + step, ((WideMiddle * value) + WideBias) >> WideShift);
        AdjustPair(pixels, edgeSampleIndex - step - step - step, edgeSampleIndex + step + step, ((WideOuter * value) + WideBias) >> WideShift);
    }

    /// <summary>Computes the signed, saturated correction shared by the filter variants.</summary>
    /// <param name="taps">The central four samples.</param>
    /// <param name="includeOuter">Whether the second pair contributes to the correction.</param>
    /// <returns>The unrounded correction.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Correction(Vp8FilterTaps taps, bool includeOuter)
    {
        var outer = includeOuter ? ClampSigned(taps.SecondBefore - taps.SecondAfter) : 0;
        return ClampSigned(outer + (CenterWeight * (taps.ClosestAfter - taps.ClosestBefore)));
    }

    /// <summary>Moves one pair of samples towards one another by the same signed amount.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="before">The index before the edge.</param>
    /// <param name="after">The index after the edge.</param>
    /// <param name="adjustment">The signed adjustment.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AdjustPair(Span<byte> pixels, int before, int after, int adjustment)
    {
        pixels[before] = Vp8Inverse.Clip(pixels[before] + adjustment);
        pixels[after] = Vp8Inverse.Clip(pixels[after] - adjustment);
    }

    /// <summary>Clips intermediate arithmetic to VP8's signed sample range.</summary>
    /// <param name="value">The intermediate value.</param>
    /// <returns>The saturated value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClampSigned(int value) => Math.Clamp(value, sbyte.MinValue, sbyte.MaxValue);
}
