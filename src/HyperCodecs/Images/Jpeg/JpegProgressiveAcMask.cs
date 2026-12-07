// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Finds nonzero coefficients by comparing consecutive zigzag values in parallel.</summary>
internal static class JpegProgressiveAcMask
{
    /// <summary>Returns a bit per nonzero coefficient in an AC band of a complete block.</summary>
    /// <param name="block">The complete 64-coefficient block in zigzag order.</param>
    /// <param name="last">The last coefficient index needed by the scan.</param>
    /// <returns>The nonzero mask, which may also include coefficients outside the band.</returns>
    internal static ulong Nonzero(ReadOnlySpan<short> block, int last)
    {
        ref var start = ref MemoryMarshal.GetReference(block);
        if (Vector128.IsHardwareAccelerated && last < Vector128<short>.Count)
        {
            return ~Vector128.Equals(Vector128.LoadUnsafe(ref start), Vector128<short>.Zero).ExtractMostSignificantBits();
        }

        if (Vector512.IsHardwareAccelerated)
        {
            var lower = Vector512.Equals(Vector512.LoadUnsafe(ref start), Vector512<short>.Zero).ExtractMostSignificantBits();
            var upper = Vector512.Equals(Vector512.LoadUnsafe(ref start, (nuint)Vector512<short>.Count), Vector512<short>.Zero).ExtractMostSignificantBits();
            return ~(lower | (upper << Vector512<short>.Count));
        }

        return Vector128.IsHardwareAccelerated ? NonzeroVectors(ref start) : NonzeroScalar(block, last);
    }

    /// <summary>Builds the mask at the available 128- or 256-bit width.</summary>
    /// <param name="start">The first coefficient of the full block.</param>
    /// <returns>The nonzero coefficient mask.</returns>
    private static ulong NonzeroVectors(ref short start)
    {
        var zero = 0UL;
        var lanes = Vector256.IsHardwareAccelerated ? Vector256<short>.Count : Vector128<short>.Count;
        for (var index = 0; index < JpegDctOrder.Coefficients; index += lanes)
        {
            var matches = Vector256.IsHardwareAccelerated
                ? Vector256.Equals(Vector256.LoadUnsafe(ref start, (nuint)index), Vector256<short>.Zero).ExtractMostSignificantBits()
                : Vector128.Equals(Vector128.LoadUnsafe(ref start, (nuint)index), Vector128<short>.Zero).ExtractMostSignificantBits();
            zero |= (ulong)matches << index;
        }

        return ~zero;
    }

    /// <summary>Tests coefficients individually without hardware intrinsics.</summary>
    /// <param name="block">The complete coefficient block.</param>
    /// <param name="last">The final coefficient to visit.</param>
    /// <returns>The nonzero coefficient mask.</returns>
    private static ulong NonzeroScalar(ReadOnlySpan<short> block, int last)
    {
        var nonzero = 0UL;
        for (var index = 0; index <= last; index++)
        {
            nonzero |= (block[index] != 0 ? 1UL : 0) << index;
        }

        return nonzero;
    }
}
