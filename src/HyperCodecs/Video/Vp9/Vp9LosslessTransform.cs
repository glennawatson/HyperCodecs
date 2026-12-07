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

        TransformColumns(values);
        for (var row = 0; row < Side; row++)
        {
            var residual = values.Slice(row * Side, Side);
            var line = target.Slice(row * stride, Side);
            for (var col = 0; col < Side; col++)
            {
                line[col] = (byte)Math.Clamp(line[col] + residual[col], 0, byte.MaxValue);
            }
        }
    }

    /// <summary>Applies the same inverse butterfly to all four columns.</summary>
    /// <param name="values">The row transformed residuals.</param>
    private static void TransformColumns(Span<int> values)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            TransformColumnsVector(values);
            return;
        }

        for (var col = 0; col < Side; col++)
        {
            Transform(values, col, Side, 0);
        }
    }

    /// <summary>Applies the lifting steps with one vector lane per column.</summary>
    /// <param name="values">The row transformed residuals.</param>
    private static void TransformColumnsVector(Span<int> values)
    {
        var a = Vector128.LoadUnsafe(ref values[0]);
        var c = Vector128.LoadUnsafe(ref values[Side]);
        var d = Vector128.LoadUnsafe(ref values[Third * Side]);
        var b = Vector128.LoadUnsafe(ref values[(Side - 1) * Side]);
        a += c;
        d -= b;
        var e = (a - d) >> 1;
        b = e - b;
        c = e - c;
        (a - b).StoreUnsafe(ref values[0]);
        b.StoreUnsafe(ref values[Side]);
        c.StoreUnsafe(ref values[Third * Side]);
        (d + c).StoreUnsafe(ref values[(Side - 1) * Side]);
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
        var a = values[offset] >> shift;
        var c = values[second] >> shift;
        var d = values[third] >> shift;
        var b = values[fourth] >> shift;
        a += c;
        d -= b;
        var e = (a - d) >> 1;
        b = e - b;
        c = e - c;
        values[offset] = a - b;
        values[second] = b;
        values[third] = c;
        values[fourth] = d + c;
    }
}
