// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Transforms and quantises all eight discrete cosine transform columns simultaneously (T.81 A.3.3 and F.1.1.4).</summary>
internal static class JpegForwardDiscreteCosineTransformColumns
{
    /// <summary>The number of source values in a row.</summary>
    private const int Side = JpegDiscreteCosineTransformOrder.Side;

    /// <summary>The number of rows in each half of a block.</summary>
    private const int HalfBlock = Side / 2;

    /// <summary>The rounding bias for the magnitude of a quantised coefficient.</summary>
    private const float Half = 0.5F;

    /// <summary>Uses a lane per horizontal frequency and stores natural-order coefficients.</summary>
    /// <param name="workspace">The horizontal transform results in row order.</param>
    /// <param name="basis">The vertical weights in frequency order.</param>
    /// <param name="factors">The reciprocal quantisation table steps.</param>
    /// <param name="destination">The quantised block in frequency order.</param>
    internal static void Quantise(ReadOnlySpan<float> workspace, ReadOnlySpan<float> basis, ReadOnlySpan<float> factors, Span<int> destination)
    {
        ref var upper = ref MemoryMarshal.GetReference(workspace);
        ref var lower = ref Unsafe.Add(ref upper, HalfBlock * Side);
        ref var steps = ref MemoryMarshal.GetReference(factors);
        ref var output = ref MemoryMarshal.GetReference(destination);
        var bias = Vector256.Create(Half);
        for (var offset = 0; offset < JpegDiscreteCosineTransformOrder.Coefficients; offset += Side)
        {
            ref var weights = ref MemoryMarshal.GetReference(basis[offset..]);
            var top = DotHalf(ref upper, ref weights);
            var bottom = DotHalf(ref lower, ref Unsafe.Add(ref weights, HalfBlock));
            var scaled = (top + bottom) * Vector256.LoadUnsafe(ref steps, (nuint)offset);
            var adjustment = Vector256.ConditionalSelect(Vector256.LessThan(scaled, Vector256<float>.Zero), -bias, bias);
            Vector256.ConvertToInt32(scaled + adjustment).StoreUnsafe(ref output, (nuint)offset);
        }
    }

    /// <summary>Accumulates four products per column in the same pair order as the eight-lane dot product.</summary>
    /// <param name="source">The first row of a half block.</param>
    /// <param name="weights">Four consecutive weights for one frequency.</param>
    /// <returns>Eight partial vertical dot products.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> DotHalf(ref float source, ref float weights)
    {
        const int ThirdWeight = 2;
        const int FourthWeight = 3;
        var first = Vector256.LoadUnsafe(ref source) * Vector256.Create(weights);
        var second = Vector256.LoadUnsafe(ref source, Side) * Vector256.Create(Unsafe.Add(ref weights, 1));
        var third = Vector256.LoadUnsafe(ref source, ThirdWeight * Side) * Vector256.Create(Unsafe.Add(ref weights, ThirdWeight));
        var fourth = Vector256.LoadUnsafe(ref source, FourthWeight * Side) * Vector256.Create(Unsafe.Add(ref weights, FourthWeight));
        return (first + second) + (third + fourth);
    }
}
