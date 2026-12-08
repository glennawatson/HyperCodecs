// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Finds the nonzero detail positions of a quantised block in scan order.</summary>
internal static class JpegDetailMask
{
    /// <summary>Gathers eight coefficients at a time and excludes the average coefficient.</summary>
    /// <param name="coefficients">The 64 quantised coefficients in natural order.</param>
    /// <returns>A bit at each nonzero detail position.</returns>
    internal static unsafe ulong Nonzero(ReadOnlySpan<int> coefficients)
    {
        Debug.Assert(coefficients.Length == JpegDiscreteCosineTransformOrder.Coefficients, "A JPEG block has 64 coefficients.");
        if (!coefficients[1..].ContainsAnyExcept(0))
        {
            return 0;
        }

        var zero = 0UL;
        fixed (int* source = coefficients)
        {
            fixed (byte* indices = JpegDiscreteCosineTransformOrder.Zigzag)
            {
                for (var offset = 0; offset < JpegDiscreteCosineTransformOrder.Coefficients; offset += Vector256<int>.Count)
                {
                    var scan = Avx2.ConvertToVector256Int32(indices + offset);
                    var values = Avx2.GatherVector256(source, scan, sizeof(int));
                    var matches = Vector256.Equals(values, Vector256<int>.Zero).ExtractMostSignificantBits();
                    zero |= (ulong)matches << offset;
                }
            }
        }

        return ~zero & ~1UL;
    }
}
