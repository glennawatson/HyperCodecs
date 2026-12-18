// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Finds nonzero coefficients by comparing consecutive zigzag values in parallel.</summary>
internal static class JpegProgressiveDetailMask
{
    /// <summary>Returns a bit per nonzero coefficient in an detail band of a complete block.</summary>
    /// <param name="block">The complete 64-coefficient block in zigzag order.</param>
    /// <param name="last">The last coefficient index needed by the scan.</param>
    /// <returns>The nonzero mask, which may also include coefficients outside the band.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong Nonzero(ReadOnlySpan<short> block, int last) =>
        Nonzero(block, last, ChooseWidth(Vector128.IsHardwareAccelerated, Vector256.IsHardwareAccelerated, Vector512.IsHardwareAccelerated, last));

    /// <summary>Returns the nonzero mask using a chosen vector width.</summary>
    /// <param name="block">The complete 64-coefficient block in zigzag order.</param>
    /// <param name="last">The last coefficient index needed by the scan.</param>
    /// <param name="width">The vector width to use.</param>
    /// <returns>The nonzero mask, which may also include coefficients outside the band.</returns>
    internal static ulong Nonzero(ReadOnlySpan<short> block, int last, JpegMaskWidth width) => width switch
    {
        JpegMaskWidth.LowVector128 => NonzeroLowVector128(block),
        JpegMaskWidth.Vector128 => NonzeroVector128(block),
        JpegMaskWidth.Vector256 => NonzeroVector256(block),
        JpegMaskWidth.Vector512 => NonzeroVector512(block),
        _ => NonzeroScalar(block, last),
    };

    /// <summary>Chooses the vector width from the available hardware acceleration.</summary>
    /// <param name="vector128">Whether 128-bit vectors are accelerated.</param>
    /// <param name="vector256">Whether 256-bit vectors are accelerated.</param>
    /// <param name="vector512">Whether 512-bit vectors are accelerated.</param>
    /// <param name="last">The last coefficient index needed by the scan.</param>
    /// <returns>The widest useful width.</returns>
    internal static JpegMaskWidth ChooseWidth(bool vector128, bool vector256, bool vector512, int last)
    {
        if (vector128 && last < Vector128<short>.Count)
        {
            return JpegMaskWidth.LowVector128;
        }

        if (vector512)
        {
            return JpegMaskWidth.Vector512;
        }

        if (vector256)
        {
            return JpegMaskWidth.Vector256;
        }

        return vector128 ? JpegMaskWidth.Vector128 : JpegMaskWidth.Scalar;
    }

    /// <summary>Tests the first eight coefficients with one 128-bit comparison.</summary>
    /// <param name="block">The complete coefficient block.</param>
    /// <returns>The nonzero mask of the first eight coefficients.</returns>
    internal static ulong NonzeroLowVector128(ReadOnlySpan<short> block) =>
        ~Vector128.Equals(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(block)), Vector128<short>.Zero).ExtractMostSignificantBits();

    /// <summary>Tests the whole block with two 512-bit comparisons.</summary>
    /// <param name="block">The complete coefficient block.</param>
    /// <returns>The nonzero coefficient mask.</returns>
    internal static ulong NonzeroVector512(ReadOnlySpan<short> block)
    {
        ref var start = ref MemoryMarshal.GetReference(block);
        var lower = Vector512.Equals(Vector512.LoadUnsafe(ref start), Vector512<short>.Zero).ExtractMostSignificantBits();
        var upper = Vector512.Equals(Vector512.LoadUnsafe(ref start, (nuint)Vector512<short>.Count), Vector512<short>.Zero).ExtractMostSignificantBits();
        return ~(lower | (upper << Vector512<short>.Count));
    }

    /// <summary>Tests the whole block with 256-bit comparisons.</summary>
    /// <param name="block">The complete coefficient block.</param>
    /// <returns>The nonzero coefficient mask.</returns>
    internal static ulong NonzeroVector256(ReadOnlySpan<short> block)
    {
        ref var start = ref MemoryMarshal.GetReference(block);
        var zero = 0UL;
        for (var index = 0; index < JpegDiscreteCosineTransformOrder.Coefficients; index += Vector256<short>.Count)
        {
            zero |= (ulong)Vector256.Equals(Vector256.LoadUnsafe(ref start, (nuint)index), Vector256<short>.Zero).ExtractMostSignificantBits() << index;
        }

        return ~zero;
    }

    /// <summary>Tests the whole block with 128-bit comparisons.</summary>
    /// <param name="block">The complete coefficient block.</param>
    /// <returns>The nonzero coefficient mask.</returns>
    internal static ulong NonzeroVector128(ReadOnlySpan<short> block)
    {
        ref var start = ref MemoryMarshal.GetReference(block);
        var zero = 0UL;
        for (var index = 0; index < JpegDiscreteCosineTransformOrder.Coefficients; index += Vector128<short>.Count)
        {
            zero |= (ulong)Vector128.Equals(Vector128.LoadUnsafe(ref start, (nuint)index), Vector128<short>.Zero).ExtractMostSignificantBits() << index;
        }

        return ~zero;
    }

    /// <summary>Tests coefficients individually without hardware intrinsics.</summary>
    /// <param name="block">The complete coefficient block.</param>
    /// <param name="last">The final coefficient to visit.</param>
    /// <returns>The nonzero coefficient mask.</returns>
    internal static ulong NonzeroScalar(ReadOnlySpan<short> block, int last)
    {
        var nonzero = 0UL;
        for (var index = 0; index <= last; index++)
        {
            nonzero |= (block[index] != 0 ? 1UL : 0) << index;
        }

        return nonzero;
    }
}
