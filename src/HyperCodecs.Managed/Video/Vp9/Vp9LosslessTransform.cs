// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.Vp9;

/// <summary>Reconstructs lossless samples using the VP9 sections 8.6 and 8.7 inverse Walsh transform.</summary>
internal static class Vp9LosslessTransform
{
    /// <summary>Samples per line of a 4x4 lossless transform.</summary>
    private const int Side = Vp9Tokens.Side;

    /// <summary>The index of the third sample or transform row.</summary>
    private const int Third = 2;

    /// <summary>The prescaling of the row transform.</summary>
    private const int RowBits = 2;

    /// <summary>Transforms residual coefficients and adds them to a predicted plane block.</summary>
    /// <param name="values">The dequantized 4x4 coefficients in raster order.</param>
    /// <param name="target">The predicted plane starting at the transform block.</param>
    /// <param name="stride">Samples per plane row.</param>
    internal static void Add(Span<int> values, Span<byte> target, int stride)
    {
        for (var row = 0; row < Side; row++)
        {
            Transform(values, row * Side, 1, RowBits);
        }

        TransformColumns(values, Vector128.IsHardwareAccelerated);
        for (var row = 0; row < Side; row++)
        {
            var residual = values.Slice(row * Side, Side);
            var line = target.Slice(row * stride, Side);
            for (var column = 0; column < Side; column++)
            {
                line[column] = (byte)Math.Clamp(line[column] + residual[column], 0, byte.MaxValue);
            }
        }
    }

    /// <summary>Applies the same inverse butterfly to all four columns, with vector lanes where they are hardware accelerated.</summary>
    /// <param name="values">The row transformed residuals.</param>
    /// <param name="vector">Whether to use one vector lane per column instead of scalar code.</param>
    internal static void TransformColumns(Span<int> values, bool vector)
    {
        if (vector)
        {
            TransformColumnsVector(values);
            return;
        }

        for (var column = 0; column < Side; column++)
        {
            Transform(values, column, Side, 0);
        }
    }

    /// <summary>Applies the lifting steps with one vector lane per column.</summary>
    /// <param name="values">The row transformed residuals.</param>
    private static void TransformColumnsVector(Span<int> values)
    {
        var firstValue = Vector128.LoadUnsafe(ref values[0]);
        var secondValue = Vector128.LoadUnsafe(ref values[Side]);
        var thirdValue = Vector128.LoadUnsafe(ref values[Third * Side]);
        var fourthValue = Vector128.LoadUnsafe(ref values[(Side - 1) * Side]);
        firstValue += secondValue;
        thirdValue -= fourthValue;
        var halfDifference = (firstValue - thirdValue) >> 1;
        fourthValue = halfDifference - fourthValue;
        secondValue = halfDifference - secondValue;
        (firstValue - fourthValue).StoreUnsafe(ref values[0]);
        fourthValue.StoreUnsafe(ref values[Side]);
        secondValue.StoreUnsafe(ref values[Third * Side]);
        (thirdValue + secondValue).StoreUnsafe(ref values[(Side - 1) * Side]);
    }

    /// <summary>Applies the reversible lifting steps to four strided values.</summary>
    /// <param name="values">The transformation workspace.</param>
    /// <param name="offset">The first input position.</param>
    /// <param name="step">The number of elements between consecutive inputs.</param>
    /// <param name="shift">The prescaling of the input samples.</param>
    private static void Transform(Span<int> values, int offset, int step, int shift)
    {
        var second = offset + step;
        var third = offset + (Third * step);
        var fourth = offset + ((Side - 1) * step);
        var firstValue = values[offset] >> shift;
        var secondValue = values[second] >> shift;
        var thirdValue = values[third] >> shift;
        var fourthValue = values[fourth] >> shift;
        firstValue += secondValue;
        thirdValue -= fourthValue;
        var halfDifference = (firstValue - thirdValue) >> 1;
        fourthValue = halfDifference - fourthValue;
        secondValue = halfDifference - secondValue;
        values[offset] = firstValue - fourthValue;
        values[second] = fourthValue;
        values[third] = secondValue;
        values[fourth] = thirdValue + secondValue;
    }
}
