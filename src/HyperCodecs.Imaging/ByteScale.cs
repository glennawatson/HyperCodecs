// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Multiplies channel bytes by factors out of 255, rounding to nearest, the same way on every path.</summary>
internal static class ByteScale
{
    /// <summary>Half of 256, added before the divide by 255 so it rounds to nearest.</summary>
    private const int RoundingBias = 128;

    /// <summary>The bits in a byte.</summary>
    private const int ByteShift = 8;

    /// <summary>Divides a product of two channel values by 255, rounding to nearest.</summary>
    /// <param name="product">The product, at most 255 times 255.</param>
    /// <returns>The rounded quotient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int DivideBy255(int product)
    {
        var biased = product + RoundingBias;
        return (biased + (biased >> ByteShift)) >> ByteShift;
    }

    /// <summary>Multiplies sixteen channel values by sixteen factors out of 255, rounding to nearest.</summary>
    /// <param name="values">The channel values.</param>
    /// <param name="factors">The factors.</param>
    /// <returns>The scaled channel values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> Multiply(Vector128<byte> values, Vector128<byte> factors)
    {
        var rounding = Vector128.Create((ushort)RoundingBias);
        var low = (Vector128.WidenLower(values) * Vector128.WidenLower(factors)) + rounding;
        var high = (Vector128.WidenUpper(values) * Vector128.WidenUpper(factors)) + rounding;
        return Vector128.Narrow((low + (low >>> ByteShift)) >>> ByteShift, (high + (high >>> ByteShift)) >>> ByteShift);
    }

    /// <summary>Multiplies thirty-two channel values by thirty-two factors out of 255, rounding to nearest.</summary>
    /// <param name="values">The channel values.</param>
    /// <param name="factors">The factors.</param>
    /// <returns>The scaled channel values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<byte> Multiply(Vector256<byte> values, Vector256<byte> factors)
    {
        var rounding = Vector256.Create((ushort)RoundingBias);
        var low = (Vector256.WidenLower(values) * Vector256.WidenLower(factors)) + rounding;
        var high = (Vector256.WidenUpper(values) * Vector256.WidenUpper(factors)) + rounding;
        return Vector256.Narrow((low + (low >>> ByteShift)) >>> ByteShift, (high + (high >>> ByteShift)) >>> ByteShift);
    }
}
