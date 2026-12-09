// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Applies the separable forward discrete cosine transform and quantisation defined by T.81 A.3.3, F.1.1.3 and F.1.1.4.</summary>
internal static class JpegForwardDiscreteCosineTransform
{
    /// <summary>The rounding adjustment for the quantised coefficient magnitude.</summary>
    private const float Half = 0.5F;

    /// <summary>Half the cosine of π/16.</summary>
    private const float Cosine1 = 0.49039264F;

    /// <summary>Half the cosine of 2π/16.</summary>
    private const float Cosine2 = 0.46193977F;

    /// <summary>Half the cosine of 3π/16.</summary>
    private const float Cosine3 = 0.41573481F;

    /// <summary>The normalized average weight, also half the cosine of 4π/16.</summary>
    private const float Cosine4 = 0.35355339F;

    /// <summary>Half the cosine of 5π/16.</summary>
    private const float Cosine5 = 0.27778512F;

    /// <summary>Half the cosine of 6π/16.</summary>
    private const float Cosine6 = 0.19134172F;

    /// <summary>Half the cosine of 7π/16.</summary>
    private const float Cosine7 = 0.09754516F;

    /// <summary>Gets the normalized transform weights indexed by frequency, then sample position.</summary>
    private static ReadOnlySpan<float> Basis =>
    [
        Cosine4, Cosine4, Cosine4, Cosine4, Cosine4, Cosine4, Cosine4, Cosine4,
        Cosine1, Cosine3, Cosine5, Cosine7, -Cosine7, -Cosine5, -Cosine3, -Cosine1,
        Cosine2, Cosine6, -Cosine6, -Cosine2, -Cosine2, -Cosine6, Cosine6, Cosine2,
        Cosine3, -Cosine7, -Cosine1, -Cosine5, Cosine5, Cosine1, Cosine7, -Cosine3,
        Cosine4, -Cosine4, -Cosine4, Cosine4, Cosine4, -Cosine4, -Cosine4, Cosine4,
        Cosine5, -Cosine1, Cosine7, Cosine3, -Cosine3, -Cosine7, Cosine1, -Cosine5,
        Cosine6, -Cosine2, Cosine2, -Cosine6, -Cosine6, Cosine2, -Cosine2, Cosine6,
        Cosine7, -Cosine5, Cosine3, -Cosine1, Cosine1, -Cosine3, Cosine5, -Cosine7,
    ];

    /// <summary>Transforms one component block into quantised coefficients in natural order.</summary>
    /// <param name="source">The centered component samples in row-major order.</param>
    /// <param name="factors">The reciprocal quantisation step for each coefficient.</param>
    /// <param name="destination">The quantised coefficients in frequency order.</param>
    internal static void Transform(ReadOnlySpan<float> source, ReadOnlySpan<float> factors, Span<int> destination)
    {
        if (!source[1..].ContainsAnyExcept(source[0]))
        {
            destination[0] = Quantise(source[0] * JpegDiscreteCosineTransformOrder.Side * factors[0]);
            destination[1..].Clear();
            return;
        }

        Span<float> workspace = stackalloc float[JpegDiscreteCosineTransformOrder.Coefficients];
        if (Vector256.IsHardwareAccelerated)
        {
            TransformRowsWide(source, workspace);
            JpegForwardDiscreteCosineTransformColumns.Quantise(workspace, Basis, factors, destination);
            return;
        }

        TransformRows(source, workspace);
        QuantiseColumns(workspace, factors, destination);
    }

    /// <summary>Loads each full row once and reuses it for all horizontal frequencies.</summary>
    /// <param name="samples">The centered component samples.</param>
    /// <param name="workspace">The horizontal transform results in row order.</param>
    private static void TransformRowsWide(ReadOnlySpan<float> samples, Span<float> workspace)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        ref var source = ref MemoryMarshal.GetReference(samples);
        ref var basis = ref MemoryMarshal.GetReference(Basis);
        for (var row = 0; row < JpegDiscreteCosineTransformOrder.Coefficients; row += Side)
        {
            var values = Vector256.LoadUnsafe(ref source, (nuint)row);
            var target = workspace.Slice(row, Side);
            for (var column = 0; column < Side; column++)
            {
                var weights = Vector256.LoadUnsafe(ref basis, (nuint)(column * Side));
                target[column] = Vector256.Dot(values, weights);
            }
        }
    }

    /// <summary>Transforms each row into the transposed layout used by narrow and scalar dot products.</summary>
    /// <param name="samples">The centered component samples.</param>
    /// <param name="workspace">The transposed intermediate block.</param>
    private static void TransformRows(ReadOnlySpan<float> samples, Span<float> workspace)
    {
        for (var row = 0; row < JpegDiscreteCosineTransformOrder.Side; row++)
        {
            var values = samples.Slice(row * JpegDiscreteCosineTransformOrder.Side, JpegDiscreteCosineTransformOrder.Side);
            for (var column = 0; column < JpegDiscreteCosineTransformOrder.Side; column++)
            {
                var weights = Basis.Slice(column * JpegDiscreteCosineTransformOrder.Side, JpegDiscreteCosineTransformOrder.Side);
                workspace[row + (column * JpegDiscreteCosineTransformOrder.Side)] = Dot(values, weights);
            }
        }
    }

    /// <summary>Transforms the remaining axis and applies the quantisation step.</summary>
    /// <param name="workspace">The transposed intermediate block.</param>
    /// <param name="factors">The reciprocal quantisation step for each coefficient.</param>
    /// <param name="destination">The quantised frequencies in natural order.</param>
    private static void QuantiseColumns(ReadOnlySpan<float> workspace, ReadOnlySpan<float> factors, Span<int> destination)
    {
        for (var row = 0; row < JpegDiscreteCosineTransformOrder.Side; row++)
        {
            var weights = Basis.Slice(row * JpegDiscreteCosineTransformOrder.Side, JpegDiscreteCosineTransformOrder.Side);
            for (var column = 0; column < JpegDiscreteCosineTransformOrder.Side; column++)
            {
                var values = workspace.Slice(column * JpegDiscreteCosineTransformOrder.Side, JpegDiscreteCosineTransformOrder.Side);
                var index = (row * JpegDiscreteCosineTransformOrder.Side) + column;
                destination[index] = Quantise(Dot(values, weights) * factors[index]);
            }
        }
    }

    /// <summary>Rounds a scaled coefficient to the nearest integer, away from zero at a tie.</summary>
    /// <param name="value">One transformed coefficient scaled by its reciprocal quantisation step.</param>
    /// <returns>The quantised coefficient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Quantise(float value) => (int)(value < 0F ? value - Half : value + Half);

    /// <summary>Computes a direction of the transform using SIMD when available.</summary>
    /// <param name="samples">The eight samples in this transform direction.</param>
    /// <param name="weights">The eight normalized weights.</param>
    /// <returns>The value at the selected frequency.</returns>
    private static float Dot(ReadOnlySpan<float> samples, ReadOnlySpan<float> weights)
    {
        ref var left = ref MemoryMarshal.GetReference(samples);
        ref var right = ref MemoryMarshal.GetReference(weights);
        if (Vector128.IsHardwareAccelerated)
        {
            var offset = (nuint)Vector128<float>.Count;
            var low = Vector128.Dot(Vector128.LoadUnsafe(ref left), Vector128.LoadUnsafe(ref right));
            var high = Vector128.Dot(Vector128.LoadUnsafe(ref left, offset), Vector128.LoadUnsafe(ref right, offset));
            return low + high;
        }

        var sum = 0F;
        for (var index = 0; index < JpegDiscreteCosineTransformOrder.Side; index++)
        {
            sum += samples[index] * weights[index];
        }

        return sum;
    }
}
