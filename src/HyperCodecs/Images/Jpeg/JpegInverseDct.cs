// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Reconstructs a data unit with the separable inverse transform in T.81 A.3.3.</summary>
internal static class JpegInverseDct
{
    /// <summary>A level-space rounding adjustment for an integer sample.</summary>
    internal const float RoundingBias = 0.5F;

    /// <summary>Half the cosine of π/16.</summary>
    internal const float Cosine1 = 0.49039264F;

    /// <summary>Half the cosine of 2π/16.</summary>
    internal const float Cosine2 = 0.46193977F;

    /// <summary>Half the cosine of 3π/16.</summary>
    internal const float Cosine3 = 0.41573481F;

    /// <summary>Half the cosine of 4π/16, also the normalized DC weight.</summary>
    internal const float Cosine4 = 0.35355339F;

    /// <summary>Half the cosine of 5π/16.</summary>
    internal const float Cosine5 = 0.27778512F;

    /// <summary>Half the cosine of 6π/16.</summary>
    internal const float Cosine6 = 0.19134172F;

    /// <summary>Half the cosine of 7π/16.</summary>
    internal const float Cosine7 = 0.09754516F;

    /// <summary>The eight-bit sample precision.</summary>
    private const int BytePrecision = 8;

    /// <summary>Gets the normalized cosine weights, indexed by output coordinate, then input frequency.</summary>
    private static ReadOnlySpan<float> Basis =>
    [
        Cosine4, Cosine1, Cosine2, Cosine3, Cosine4, Cosine5, Cosine6, Cosine7,
        Cosine4, Cosine3, Cosine6, -Cosine7, -Cosine4, -Cosine1, -Cosine2, -Cosine5,
        Cosine4, Cosine5, -Cosine6, -Cosine1, -Cosine4, Cosine7, Cosine2, Cosine3,
        Cosine4, Cosine7, -Cosine2, -Cosine5, Cosine4, Cosine3, -Cosine6, -Cosine1,
        Cosine4, -Cosine7, -Cosine2, Cosine5, Cosine4, -Cosine3, -Cosine6, Cosine1,
        Cosine4, -Cosine5, -Cosine6, Cosine1, -Cosine4, -Cosine7, Cosine2, -Cosine3,
        Cosine4, -Cosine3, Cosine6, Cosine7, -Cosine4, Cosine1, -Cosine2, Cosine5,
        Cosine4, -Cosine1, Cosine2, -Cosine3, Cosine4, -Cosine5, Cosine6, -Cosine7,
    ];

    /// <summary>Transforms one quantised coefficient block into native-grid eight-bit samples.</summary>
    /// <param name="coefficients">The 64 coefficients in row-major order.</param>
    /// <param name="quantisation">The matching 64 quantisation factors.</param>
    /// <param name="output">The start of the block in the padded sample plane.</param>
    /// <param name="stride">The distance in bytes between two output rows.</param>
    /// <param name="precision">The original precision of a frame sample.</param>
    internal static void Write(
        ReadOnlySpan<int> coefficients,
        ReadOnlySpan<ushort> quantisation,
        Span<byte> output,
        int stride,
        int precision)
    {
        var midpoint = 1 << (precision - 1);
        var maximum = (1 << precision) - 1;
        if (!coefficients[1..].ContainsAnyExcept(0))
        {
            var sample = Normalize(((float)coefficients[0] * quantisation[0]) / JpegDctOrder.Side, midpoint, maximum);
            for (var y = 0; y < JpegDctOrder.Side; y++)
            {
                output.Slice(y * stride, JpegDctOrder.Side).Fill(sample);
            }

            return;
        }

        if (Vector128.IsHardwareAccelerated)
        {
            JpegInverseDctVectors.Write(coefficients, quantisation, output, stride, midpoint, maximum);
            return;
        }

        Span<float> workspace = stackalloc float[JpegDctOrder.Coefficients];
        TransformRows(coefficients, quantisation, workspace);
        WriteColumns(workspace, output, stride, midpoint, maximum);
    }

    /// <summary>Transforms a coefficient block and adds its signed samples to an existing eight-bit prediction.</summary>
    /// <param name="coefficients">The coefficients in row-major order.</param>
    /// <param name="quantisation">The matching quantisation factors.</param>
    /// <param name="prediction">The destination starting at the first predicted sample.</param>
    /// <param name="stride">The distance between prediction rows.</param>
    internal static void Add(ReadOnlySpan<int> coefficients, ReadOnlySpan<ushort> quantisation, Span<byte> prediction, int stride)
    {
        const int Side = JpegDctOrder.Side;
        Span<float> workspace = stackalloc float[JpegDctOrder.Coefficients];
        TransformRows(coefficients, quantisation, workspace);
        for (var y = 0; y < Side; y++)
        {
            var weights = Basis.Slice(y * Side, Side);
            var row = prediction.Slice(y * stride, Side);
            for (var x = 0; x < Side; x++)
            {
                var residual = Dot(workspace.Slice(x * Side, Side), weights);
                row[x] = (byte)Math.Clamp(residual + row[x] + RoundingBias, 0, byte.MaxValue);
            }
        }
    }

    /// <summary>Adds a dequantized constant coefficient to an eight-bit prediction.</summary>
    /// <param name="coefficient">The block's only nonzero coefficient.</param>
    /// <param name="prediction">The destination starting at the first predicted sample.</param>
    /// <param name="stride">The distance between prediction rows.</param>
    internal static void AddConstant(int coefficient, Span<byte> prediction, int stride)
    {
        const int Side = JpegDctOrder.Side;

        // Keep both products so the rounding is the same as two passes through the transform.
        var residual = (coefficient * Cosine4) * Cosine4;
        for (var row = 0; row < Side; row++)
        {
            var samples = prediction.Slice(row * stride, Side);
            for (var column = 0; column < Side; column++)
            {
                samples[column] = (byte)Math.Clamp(residual + samples[column] + RoundingBias, 0, byte.MaxValue);
            }
        }
    }

    /// <summary>Dequantises and transforms the frequency rows into transposed intermediate storage.</summary>
    /// <param name="coefficients">The encoded coefficients in row-major order.</param>
    /// <param name="quantisation">The factor for each coefficient.</param>
    /// <param name="workspace">The horizontally transformed columns.</param>
    private static void TransformRows(ReadOnlySpan<int> coefficients, ReadOnlySpan<ushort> quantisation, Span<float> workspace)
    {
        Span<float> row = stackalloc float[JpegDctOrder.Side];
        for (var y = 0; y < JpegDctOrder.Side; y++)
        {
            var offset = y * JpegDctOrder.Side;
            for (var x = 0; x < JpegDctOrder.Side; x++)
            {
                row[x] = (float)coefficients[offset + x] * quantisation[offset + x];
            }

            for (var x = 0; x < JpegDctOrder.Side; x++)
            {
                workspace[(x * JpegDctOrder.Side) + y] = Dot(row, Basis.Slice(x * JpegDctOrder.Side, JpegDctOrder.Side));
            }
        }
    }

    /// <summary>Transforms the remaining axis and writes spatial samples.</summary>
    /// <param name="workspace">The transposed horizontal transform.</param>
    /// <param name="output">The padded sample plane starting at the block.</param>
    /// <param name="stride">The distance between two output rows.</param>
    /// <param name="midpoint">The original precision's unsigned midpoint.</param>
    /// <param name="maximum">The largest representable sample at the original precision.</param>
    private static void WriteColumns(ReadOnlySpan<float> workspace, Span<byte> output, int stride, int midpoint, int maximum)
    {
        for (var y = 0; y < JpegDctOrder.Side; y++)
        {
            var weights = Basis.Slice(y * JpegDctOrder.Side, JpegDctOrder.Side);
            for (var x = 0; x < JpegDctOrder.Side; x++)
            {
                var column = workspace.Slice(x * JpegDctOrder.Side, JpegDctOrder.Side);
                output[(y * stride) + x] = Normalize(Dot(column, weights), midpoint, maximum);
            }
        }
    }

    /// <summary>Evaluates one separable transform on systems without SIMD.</summary>
    /// <param name="values">The eight transform inputs.</param>
    /// <param name="weights">The eight normalized cosine weights.</param>
    /// <returns>The sample along one axis.</returns>
    private static float Dot(ReadOnlySpan<float> values, ReadOnlySpan<float> weights)
    {
        var sum = 0F;
        for (var index = 0; index < JpegDctOrder.Side; index++)
        {
            sum += values[index] * weights[index];
        }

        return sum;
    }

    /// <summary>Restores the sample midpoint, clamps it and converts to eight-bit output.</summary>
    /// <param name="value">The centered transform result.</param>
    /// <param name="midpoint">The original precision's unsigned midpoint.</param>
    /// <param name="maximum">The largest representable sample at the original precision.</param>
    /// <returns>The normalized output sample.</returns>
    private static byte Normalize(float value, int midpoint, int maximum)
    {
        var sample = (int)Math.Clamp(value + midpoint + RoundingBias, 0, maximum);
        return maximum == (1 << BytePrecision) - 1
            ? (byte)sample
            : (byte)(((sample * byte.MaxValue) + (maximum >> 1)) / maximum);
    }
}
