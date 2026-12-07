// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images;

/// <summary>Averages either sRGB gray samples or linear coverage.</summary>
internal static class ImageAreaGray
{
    /// <summary>The maximum bytes processed before checking cancellation.</summary>
    private const int BatchBytes = 16_384;

    /// <summary>Reduces a block of single-channel pixels.</summary>
    /// <param name="source">The packed source rows positioned at the block.</param>
    /// <param name="block">The block dimensions and source stride.</param>
    /// <param name="coverage">Whether the samples represent linear coverage.</param>
    /// <param name="cancellationToken">Cancels reading blocks.</param>
    /// <returns>The reduced sample in the source representation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static byte Reduce(ReadOnlySpan<byte> source, ImageAreaBlock block, bool coverage, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var total = block.Count <= BatchBytes ? SumSmallBox(source, block, coverage) : SumLargeBox(source, block, coverage, cancellationToken);
        return coverage
            ? (byte)((total + (block.Count >> 1)) / block.Count)
            : IccSrgbTransfer.Encode(total / (block.Count * (double)ImageAreaSrgb.LinearMaximum));
    }

    /// <summary>Accumulates a bounded box without splitting its rows.</summary>
    /// <param name="source">The packed source at the box origin.</param>
    /// <param name="block">The box geometry.</param>
    /// <param name="coverage">Whether to average the stored values.</param>
    /// <returns>The accumulated grayscale samples.</returns>
    private static long SumSmallBox(ReadOnlySpan<byte> source, ImageAreaBlock block, bool coverage)
    {
        long total = 0;
        for (var y = 0; y < block.Height; y++)
        {
            var row = source.Slice(y * block.Stride, block.Width);
            total += coverage ? SumCoverage(row) : SumLinearLight(row);
        }

        return total;
    }

    /// <summary>Accumulates a large box while checking cancellation between bounded regions.</summary>
    /// <param name="source">The packed source at the box origin.</param>
    /// <param name="block">The box geometry.</param>
    /// <param name="coverage">Whether to average the stored values.</param>
    /// <param name="cancellationToken">Cancels accumulation.</param>
    /// <returns>The accumulated grayscale samples.</returns>
    private static long SumLargeBox(ReadOnlySpan<byte> source, ImageAreaBlock block, bool coverage, CancellationToken cancellationToken)
    {
        long total = 0;
        for (var y = 0; y < block.Height; y++)
        {
            var row = source.Slice(y * block.Stride, block.Width);
            while (!row.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var length = Math.Min(row.Length, BatchBytes);
                total += coverage ? SumCoverage(row[..length]) : SumLinearLight(row[..length]);
                row = row[length..];
            }
        }

        return total;
    }

    /// <summary>Sums the fixed-point linear values for an sRGB row segment.</summary>
    /// <param name="samples">The gray samples.</param>
    /// <returns>The sum in fixed-point linear light.</returns>
    private static long SumLinearLight(ReadOnlySpan<byte> samples)
    {
        var linear = ImageAreaSrgb.Straight;
        long sum = 0;
        foreach (var sample in samples)
        {
            sum += linear[sample];
        }

        return sum;
    }

    /// <summary>Sums coverage bytes with vectors and a scalar tail.</summary>
    /// <param name="samples">The coverage samples.</param>
    /// <returns>The sum of the bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int SumCoverage(ReadOnlySpan<byte> samples)
    {
        var sum = 0;
        if (Avx2.IsSupported && samples.Length >= Vector256<byte>.Count)
        {
            var vectors = MemoryMarshal.Cast<byte, Vector256<byte>>(samples);
            var packed = Vector256<ulong>.Zero;
            foreach (var vector in vectors)
            {
                packed += Avx2.SumAbsoluteDifferences(vector, Vector256<byte>.Zero).AsUInt64();
            }

            sum = (int)Vector256.Sum(packed);
            samples = samples[(vectors.Length * Vector256<byte>.Count)..];
        }

        if (Vector128.IsHardwareAccelerated && samples.Length >= Vector128<byte>.Count)
        {
            var vectors = MemoryMarshal.Cast<byte, Vector128<byte>>(samples);
            foreach (var vector in vectors)
            {
                sum += Vector128.Sum(Vector128.WidenLower(vector) + Vector128.WidenUpper(vector));
            }

            samples = samples[(vectors.Length * Vector128<byte>.Count)..];
        }

        foreach (var sample in samples)
        {
            sum += sample;
        }

        return sum;
    }
}
