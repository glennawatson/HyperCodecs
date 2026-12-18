// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Box-filters adjacent chroma samples around their JFIF sampling positions (T.871 §9).</summary>
internal static class JpegEncoderChroma
{
    /// <summary>The width of a subsampled tile within a chroma block.</summary>
    private const int TileWidth = JpegDiscreteCosineTransformOrder.Side / JpegEncoderSampling.HalfChroma;

    /// <summary>The bias for rounding the mean to the nearest sample.</summary>
    private const float Round = 0.5F;

    /// <summary>Writes a subsampled tile of a Cb or Cr block.</summary>
    /// <param name="source">One full-resolution chroma block, including edge extension.</param>
    /// <param name="target">The upper left location of the tile in the larger chroma block.</param>
    /// <param name="vertical">The number of original rows covered by each sample.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ReduceTile(ReadOnlySpan<float> source, Span<float> target, int vertical) =>
        ReduceTile(source, target, vertical, Vector128.IsHardwareAccelerated);

    /// <summary>Writes a subsampled tile using the selected reducer.</summary>
    /// <param name="source">The full-resolution chroma block.</param>
    /// <param name="target">The tile in the output block.</param>
    /// <param name="vertical">The height of the sample box.</param>
    /// <param name="vectorized">Whether to reduce a row with vector operations.</param>
    internal static void ReduceTile(ReadOnlySpan<float> source, Span<float> target, int vertical, bool vectorized)
    {
        var sourceStride = vertical * JpegDiscreteCosineTransformOrder.Side;
        var scale = Round / vertical;
        var outputOffset = 0;
        for (var row = 0; row < source.Length; row += sourceStride)
        {
            var upper = source.Slice(row, JpegDiscreteCosineTransformOrder.Side);
            var lower = source.Slice(row + sourceStride - JpegDiscreteCosineTransformOrder.Side, JpegDiscreteCosineTransformOrder.Side);
            var output = target[outputOffset..];
            if (vectorized)
            {
                ReduceRowVector(upper, lower, output, scale, vertical);
            }
            else
            {
                ReduceRowScalar(upper, lower, output, scale, vertical);
            }

            outputOffset += JpegDiscreteCosineTransformOrder.Side;
        }
    }

    /// <summary>Averages pairs from one or two rows and stores four subsampled values.</summary>
    /// <param name="upper">The first source row.</param>
    /// <param name="lower">The last source row.</param>
    /// <param name="target">The destination for the four values.</param>
    /// <param name="scale">The reciprocal of the number of input samples in a box.</param>
    /// <param name="vertical">The height of each box in original samples.</param>
    private static void ReduceRowVector(ReadOnlySpan<float> upper, ReadOnlySpan<float> lower, Span<float> target, float scale, int vertical)
    {
        ref var row = ref MemoryMarshal.GetReference(upper);
        var left = Vector128.LoadUnsafe(ref row);
        var right = Vector128.LoadUnsafe(ref row, (nuint)TileWidth);
        if (vertical != 1)
        {
            ref var next = ref MemoryMarshal.GetReference(lower);
            left += Vector128.LoadUnsafe(ref next);
            right += Vector128.LoadUnsafe(ref next, (nuint)TileWidth);
        }

        VectorUnzip.SeparateDoubleWords(left.AsByte(), right.AsByte(), out var even, out var odd);
        var mean = (even.AsSingle() + odd.AsSingle()) * Vector128.Create(scale);
        Vector128.Floor(mean + Vector128.Create(Round)).StoreUnsafe(ref MemoryMarshal.GetReference(target));
    }

    /// <summary>Averages pairs from one or two rows without SIMD.</summary>
    /// <param name="upper">The first source row.</param>
    /// <param name="lower">The last source row.</param>
    /// <param name="target">The destination for the four values.</param>
    /// <param name="scale">The reciprocal of the number of input samples in a box.</param>
    /// <param name="vertical">The height of each box in original samples.</param>
    private static void ReduceRowScalar(ReadOnlySpan<float> upper, ReadOnlySpan<float> lower, Span<float> target, float scale, int vertical)
    {
        for (var x = 0; x < TileWidth; x++)
        {
            var offset = x + x;
            var sum = upper[offset] + upper[offset + 1];
            if (vertical != 1)
            {
                sum += lower[offset] + lower[offset + 1];
            }

            target[x] = MathF.Floor((sum * scale) + Round);
        }
    }
}
