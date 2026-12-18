// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Classifies zigzag positions according to the current approximation bit.</summary>
/// <param name="Significant">The coefficients nonzero after this pass.</param>
/// <param name="History">The coefficients already nonzero in the previous pass.</param>
/// <param name="Corrections">The old coefficients with a set correction bit.</param>
internal readonly record struct JpegDetailRefinementMasks(ulong Significant, ulong History, ulong Corrections)
{
    /// <summary>Finds significant coefficients and corrections in the current detail band (T.81 G.1.2.2 and G.1.2.3).</summary>
    /// <param name="block">The complete block in zigzag order.</param>
    /// <param name="band">The selected coefficients and approximation bits.</param>
    /// <returns>Masks for significant coefficients and their refinement bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static JpegDetailRefinementMasks Classify(ReadOnlySpan<short> block, JpegEncoderBand band) =>
        Classify(block, band, Vector.IsHardwareAccelerated);

    /// <summary>Finds the band masks with a selected coefficient classifier.</summary>
    /// <param name="block">The complete block in zigzag order.</param>
    /// <param name="band">The selected coefficients and approximation bits.</param>
    /// <param name="vectorized">Whether to classify multiple coefficients at a time.</param>
    /// <returns>Masks for significant coefficients and their refinement bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static JpegDetailRefinementMasks Classify(ReadOnlySpan<short> block, JpegEncoderBand band, bool vectorized)
    {
        var point = (short)(1 << band.Approximation.Low);
        return vectorized ? ClassifyVectors(block, band, point) : ClassifyScalar(block, band, point);
    }

    /// <summary>Classifies each vector of consecutive zigzag coefficients with magnitude comparisons.</summary>
    /// <param name="block">The complete coefficient block.</param>
    /// <param name="band">The coefficient bounds and approximation bits.</param>
    /// <param name="point">The absolute value of this approximation bit.</param>
    /// <returns>The band masks.</returns>
    private static JpegDetailRefinementMasks ClassifyVectors(ReadOnlySpan<short> block, JpegEncoderBand band, short point)
    {
        var significant = 0UL;
        var history = 0UL;
        var corrections = 0UL;
        var refine = band.Approximation.High != 0;
        var threshold = new Vector<short>(point);
        var priorThreshold = new Vector<short>((short)(point + point));
        ref var source = ref MemoryMarshal.GetReference(block);
        for (var offset = 0; offset <= band.Last; offset += Vector<short>.Count)
        {
            var magnitudes = Vector.Abs(Vector.LoadUnsafe(ref source, (nuint)offset));
            significant |= LaneMask(Vector.GreaterThanOrEqual(magnitudes, threshold)) << offset;
            if (!refine)
            {
                continue;
            }

            history |= LaneMask(Vector.GreaterThanOrEqual(magnitudes, priorThreshold)) << offset;
            corrections |= LaneMask(Vector.Equals(magnitudes & threshold, threshold)) << offset;
        }

        var mask = band.Mask;
        return new(significant & mask, history & mask, corrections & history & mask);
    }

    /// <summary>Extracts the sign bits at the JIT's selected vector width.</summary>
    /// <param name="lanes">The comparison lanes.</param>
    /// <returns>A bit per lane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong LaneMask(Vector<short> lanes)
    {
        if (Vector<short>.Count == Vector128<short>.Count)
        {
            return lanes.AsVector128().ExtractMostSignificantBits();
        }

        return Vector<short>.Count == Vector256<short>.Count
            ? lanes.AsVector256().ExtractMostSignificantBits()
            : lanes.AsVector512().ExtractMostSignificantBits();
    }

    /// <summary>Classifies the band without hardware intrinsics.</summary>
    /// <param name="block">The complete coefficient block.</param>
    /// <param name="band">The coefficient bounds and approximation bits.</param>
    /// <param name="point">The smallest significant magnitude.</param>
    /// <returns>The band masks.</returns>
    private static JpegDetailRefinementMasks ClassifyScalar(ReadOnlySpan<short> block, JpegEncoderBand band, short point)
    {
        var significant = 0UL;
        var history = 0UL;
        var corrections = 0UL;
        var refine = band.Approximation.High != 0;
        for (var index = (int)band.First; index <= band.Last; index++)
        {
            var flag = 1UL << index;
            var magnitude = Math.Abs((int)block[index]);
            if (magnitude < point)
            {
                continue;
            }

            significant |= flag;
            if (!refine || magnitude < point + point)
            {
                continue;
            }

            history |= flag;
            corrections |= (magnitude & point) == 0 ? 0 : flag;
        }

        return new(significant, history, corrections);
    }
}
