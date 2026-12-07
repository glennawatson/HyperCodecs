// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Realigns region and background magnitude planes as they are decoded (T.800 Annex H.1).</summary>
internal static class Jpeg2000Region
{
    /// <summary>The ROI tag above all normalized magnitude bits in a wide coefficient.</summary>
    internal const long WideTag = 1L << Jpeg2000Quantization.MaximumNominalBitPlanes;

    /// <summary>Tags a previously significant region sample in its normalized absolute short magnitude.</summary>
    private const int Region = 1 << Jpeg2000Quantization.MaximumBitPlanes;

    /// <summary>Finds the unshifted magnitude of a newly significant coefficient.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The original coded magnitude plane.</param>
    /// <param name="parameters">The coefficient depth and region shift of the subband.</param>
    /// <returns>A tagged region magnitude, ordinary background magnitude, or zero in the unused gap.</returns>
    internal static T Magnitude<T>(int plane, Jpeg2000QuantizationParameters parameters)
        where T : unmanaged, IBinaryInteger<T>
    {
        var shifted = plane - parameters.RegionShift;
        if (shifted >= 0)
        {
            // Keep only the normalized magnitude plus its class; a wide Maxshift does not widen the working samples.
            return Tag<T>() | (T.One << shifted);
        }

        return plane < parameters.BitPlanes ? T.One << plane : T.Zero;
    }

    /// <summary>Gets the next bit weight, discarding ROI bits below the region cutoff.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="sample">The already significant packed sample.</param>
    /// <param name="magnitude">The current plane's significance magnitude.</param>
    /// <returns>The bit weight to add to the normalized magnitude.</returns>
    internal static T Refinement<T>(T sample, T magnitude)
        where T : unmanaged, IBinaryInteger<T>
    {
        var tag = Tag<T>();
        return magnitude < tag && T.Abs(sample) >= tag ? T.Zero : magnitude & (tag - T.One);
    }

    /// <summary>Restores a row of reversible coefficients with separate region and background precision.</summary>
    /// <param name="source">The tagged magnitudes after the last available pass.</param>
    /// <param name="target">The reconstructed coefficient row.</param>
    /// <param name="steps">The intervals available for the region and background.</param>
    internal static void RestoreRow(ReadOnlySpan<short> source, Span<int> target, in Jpeg2000RegionSteps steps)
    {
        if (!steps.Background.HasReversibleMidpoint && !steps.Region.HasReversibleMidpoint)
        {
            RestoreExactRow(source, target);
            return;
        }

        for (var index = 0; index < source.Length; index++)
        {
            var value = (int)source[index];
            target[index] = Math.Abs(value) >= Region
                ? steps.Region.RestoreReversible(value - (Math.Sign(value) * Region))
                : steps.Background.RestoreReversible(value);
        }
    }

    /// <summary>Restores an irreversible coefficient row using the precision available for each magnitude.</summary>
    /// <param name="source">The packed magnitudes.</param>
    /// <param name="target">The restored coefficient row.</param>
    /// <param name="steps">The region and background reconstruction intervals.</param>
    internal static void RestoreRow(ReadOnlySpan<short> source, Span<float> target, in Jpeg2000RegionSteps steps)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= source.Length - Vector128<short>.Count; index += Vector128<short>.Count)
            {
                var packed = Vector128.LoadUnsafe(in source[index]);
                Reconstruct(Vector128.WidenLower(packed), steps).StoreUnsafe(ref target[index]);
                Reconstruct(Vector128.WidenUpper(packed), steps).StoreUnsafe(ref target[index + Vector128<float>.Count]);
            }
        }

        for (; index < source.Length; index++)
        {
            var value = (int)source[index];
            target[index] = Math.Abs(value) >= Region
                ? Jpeg2000Quantization.ReconstructSample(value - (Math.Sign(value) * Region), steps.Region)
                : Jpeg2000Quantization.ReconstructSample(value, steps.Background);
        }
    }

    /// <summary>Restores a row of wide reversible coefficients without their ROI tags.</summary>
    /// <param name="source">The signed, tagged coefficients.</param>
    /// <param name="target">The signed, normalized coefficients.</param>
    internal static void RestoreRow(ReadOnlySpan<long> source, Span<long> target)
    {
        for (var index = 0; index < source.Length; index++)
        {
            var value = source[index];
            target[index] = Math.Abs(value) >= WideTag ? value - (Math.Sign(value) * WideTag) : value;
        }
    }

    /// <summary>Stores a row of exact reversible coefficients without their ROI tags.</summary>
    /// <param name="source">The packed magnitudes.</param>
    /// <param name="target">The restored coefficient row.</param>
    private static void RestoreExactRow(ReadOnlySpan<short> source, Span<int> target)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= source.Length - Vector128<short>.Count; index += Vector128<short>.Count)
            {
                var packed = Vector128.LoadUnsafe(in source[index]);
                Restore(Vector128.WidenLower(packed), out _).StoreUnsafe(ref target[index]);
                Restore(Vector128.WidenUpper(packed), out _).StoreUnsafe(ref target[index + Vector128<int>.Count]);
            }
        }

        for (; index < source.Length; index++)
        {
            var value = (int)source[index];
            target[index] = Math.Abs(value) >= Region ? value - (Math.Sign(value) * Region) : value;
        }
    }

    /// <summary>Selects a tag that lies above all normalized magnitude bits for the coefficient type.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <returns>The ROI discriminator in a tagged magnitude.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T Tag<T>()
        where T : unmanaged, IBinaryInteger<T> => T.CreateTruncating(typeof(T) == typeof(long) ? WideTag : Region);

    /// <summary>Removes the ROI tag from signed magnitudes and identifies the tagged lanes.</summary>
    /// <param name="packed">The padded working magnitudes, widened to integers.</param>
    /// <param name="region">The mask selecting region coefficients.</param>
    /// <returns>The signed, normalized magnitudes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Restore(Vector128<int> packed, out Vector128<int> region)
    {
        region = Vector128.GreaterThanOrEqual(Vector128.Abs(packed), Vector128.Create(Region));
        var tag = region & Vector128.Create(Region);
        var sign = Vector128.LessThan(packed, Vector128<int>.Zero);
        return packed - ((tag ^ sign) - sign);
    }

    /// <summary>Realigns and dequantizes four ROI or background coefficients.</summary>
    /// <param name="packed">The packed magnitudes.</param>
    /// <param name="steps">The separate reconstruction intervals.</param>
    /// <returns>The reconstructed coefficients.</returns>
    private static Vector128<float> Reconstruct(Vector128<int> packed, in Jpeg2000RegionSteps steps)
    {
        var values = Restore(packed, out var region);
        var midpoints = Vector128.ConditionalSelect(region, Vector128.Create(steps.Region.Midpoint), Vector128.Create(steps.Background.Midpoint));
        var thresholds = Vector128.ConditionalSelect(region, Vector128.Create(steps.Region.UnrefinedThreshold), Vector128.Create(steps.Background.UnrefinedThreshold));
        return Jpeg2000Quantization.ReconstructVector(values, midpoints, thresholds, steps.Background.HalfScale);
    }
}
