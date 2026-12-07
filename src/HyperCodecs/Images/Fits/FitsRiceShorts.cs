// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Fits;

/// <summary>Folds a complete block of 16-bit FITS Rice differences with SIMD.</summary>
internal static class FitsRiceShorts
{
    /// <summary>Moves each sample one lane right, clearing the lane for the preceding sample.</summary>
    private static readonly Vector128<ushort> PreviousLanes = Vector128.Create(ushort.MaxValue, 0, 1, 2, 3, 4, 5, 6);

    /// <summary>Builds folded differences and sums them without overflowing a 16-bit lane.</summary>
    /// <param name="source">The complete 16-bit native block.</param>
    /// <param name="residuals">The output differences, widened for Rice coding.</param>
    /// <param name="previous">The preceding sample, updated to the last sample in this block.</param>
    /// <returns>The sum of the folded differences.</returns>
    internal static uint Fold(ReadOnlySpan<byte> source, Span<uint> residuals, ref uint previous)
    {
        var samples = MemoryMarshal.Cast<byte, ushort>(source);
        ref var input = ref MemoryMarshal.GetReference(samples);
        ref var output = ref MemoryMarshal.GetReference(residuals);
        var current = Vector128.LoadUnsafe(ref input);
        var left = Vector128.Shuffle(current, PreviousLanes) | Vector128.CreateScalar((ushort)previous);
        var sum = FoldVector(current, left, ref output);
        var step = Vector128<ushort>.Count;
        for (var index = step; index < samples.Length; index += step)
        {
            current = Vector128.LoadUnsafe(ref input, (nuint)index);
            left = Vector128.LoadUnsafe(ref input, (nuint)(index - 1));
            sum += FoldVector(current, left, ref residuals[index]);
        }

        previous = samples[^1];
        return Vector128.Sum(sum);
    }

    /// <summary>Folds one vector of modular differences, returning four partial sums.</summary>
    /// <param name="current">The current samples.</param>
    /// <param name="previous">The samples to their left.</param>
    /// <param name="target">The start of the widened differences.</param>
    /// <returns>The partial sums.</returns>
    private static Vector128<uint> FoldVector(Vector128<ushort> current, Vector128<ushort> previous, ref uint target)
    {
        const int SignBit = 15;
        var difference = (current - previous).AsInt16();
        var folded = ((difference << 1) ^ (difference >> SignBit)).AsUInt16();
        var low = Vector128.WidenLower(folded);
        var high = Vector128.WidenUpper(folded);
        low.StoreUnsafe(ref target);
        high.StoreUnsafe(ref target, (nuint)Vector128<uint>.Count);
        return low + high;
    }
}
