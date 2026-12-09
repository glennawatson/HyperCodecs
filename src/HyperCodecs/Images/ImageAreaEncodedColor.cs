// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Averages four-byte pixels in their stored sample space.</summary>
internal static class ImageAreaEncodedColor
{
    /// <summary>The alpha or fourth sample in a packed pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The third color channel.</summary>
    private const int ThirdColor = Alpha - 1;

    /// <summary>Limits cancellation latency and keeps each partial sum in a 32-bit lane.</summary>
    private const int BatchBytes = 16_384;

    /// <summary>The number of pixels in a horizontal pair.</summary>
    private const int PairPixels = ImageAreaHalfReduction.Step;

    /// <summary>The total number of pixels in a two-by-two filtered box.</summary>
    private const int PairBoxPixels = PairPixels * PairPixels;

    /// <summary>The largest box whose rounded channel quotient can be safely truncated from single precision.</summary>
    private const uint FloatExactPixels = byte.MaxValue;

    /// <summary>The alpha byte of each pixel, broadcast to all four bytes.</summary>
    private static readonly Vector128<byte> AlphaShuffle = Vector128.Create((byte)0x3, 0x3, 0x3, 0x3, 0x7, 0x7, 0x7, 0x7, 0xB, 0xB, 0xB, 0xB, 0xF, 0xF, 0xF, 0xF);

    /// <summary>The alpha byte positions within a vector of four pixels.</summary>
    private static readonly Vector128<byte> AlphaLanes = Vector128.Create((byte)0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF);

    /// <summary>Reduces one complete or clipped box without intermediate pixel storage.</summary>
    /// <param name="source">The source at the block's top-left pixel.</param>
    /// <param name="output">The packed destination pixel.</param>
    /// <param name="block">The box dimensions and source stride.</param>
    /// <param name="straightAlpha">Whether stored color channels require alpha weighting.</param>
    /// <param name="cancellationToken">Cancels reading long rows.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Reduce(ReadOnlySpan<byte> source, Span<byte> output, ImageAreaBlock block, bool straightAlpha, CancellationToken cancellationToken)
    {
        if (block.Count <= BatchBytes / ImageSize.PixelBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StoreSmall(SumSmallBox(source, block, straightAlpha), (uint)block.Count, output, straightAlpha);
            return;
        }

        var totals = Vector256<ulong>.Zero;
        var rowBytes = block.Width * ImageSize.PixelBytes;
        for (var y = 0; y < block.Height; y++)
        {
            var row = source.Slice(y * block.Stride, rowBytes);
            while (!row.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = Math.Min(row.Length, BatchBytes);
                var chunk = Sum(row[..count], straightAlpha);
                totals += Widen(chunk);
                row = row[count..];
            }
        }

        Store(totals, (uint)block.Count, output, straightAlpha);
    }

    /// <summary>Averages full two-by-two boxes using one four-pixel vector per output pixel.</summary>
    /// <param name="top">The packed pixels in the first row.</param>
    /// <param name="bottom">The packed pixels in the second row.</param>
    /// <param name="output">Receives alpha-weighted averages in straight RGBA order.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void ReduceRedGreenBlueAlphaPairs(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, Span<byte> output)
    {
        var first = MemoryMarshal.Cast<byte, ulong>(top);
        var second = MemoryMarshal.Cast<byte, ulong>(bottom);
        for (var index = 0; index < first.Length; index++)
        {
            var start = index * sizeof(ulong);
            var total = Vector128.IsHardwareAccelerated
                ? Weighted(Vector128.Create(first[index], second[index]).AsByte())
                : Sum(top.Slice(start, sizeof(ulong)), straightAlpha: true) + Sum(bottom.Slice(start, sizeof(ulong)), straightAlpha: true);
            StoreSmall(total, PairBoxPixels, output.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes), straightAlpha: true);
        }
    }

    /// <summary>Averages the rightmost RGBA pixel from two clipped rows.</summary>
    /// <param name="top">One RGBA pixel from the first row.</param>
    /// <param name="bottom">One RGBA pixel from the second row.</param>
    /// <param name="output">The alpha-weighted average in straight RGBA order.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ReduceRedGreenBlueAlphaEdge(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, Span<byte> output) =>
        StoreSmall(Sum(top, straightAlpha: true) + Sum(bottom, straightAlpha: true), PairPixels, output, straightAlpha: true);

    /// <summary>Accumulates a complete small box before widening its sums.</summary>
    /// <param name="source">The first source sample of the box.</param>
    /// <param name="block">The box dimensions and source stride.</param>
    /// <param name="straightAlpha">Whether to weight colors by alpha.</param>
    /// <returns>The four channel sums.</returns>
    private static Vector128<uint> SumSmallBox(ReadOnlySpan<byte> source, ImageAreaBlock block, bool straightAlpha)
    {
        var sum = Vector128<uint>.Zero;
        var length = block.Width * ImageSize.PixelBytes;
        for (var row = 0; row < block.Height; row++)
        {
            sum += Sum(source.Slice(row * block.Stride, length), straightAlpha);
        }

        return sum;
    }

    /// <summary>Converts four partial sums to the full accumulator width.</summary>
    /// <param name="samples">The partial sums.</param>
    /// <returns>The same sums in four 64-bit lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ulong> Widen(Vector128<uint> samples) => Vector256.Create(Vector128.WidenLower(samples), Vector128.WidenUpper(samples));

    /// <summary>Accumulates channel sums for a bounded row segment.</summary>
    /// <param name="samples">The packed pixels.</param>
    /// <param name="straightAlpha">Whether stored color channels require alpha weighting.</param>
    /// <returns>Four unsigned channel sums.</returns>
    private static Vector128<uint> Sum(ReadOnlySpan<byte> samples, bool straightAlpha)
    {
        var total = Vector128<uint>.Zero;
        if (Vector128.IsHardwareAccelerated && samples.Length >= Vector128<byte>.Count)
        {
            var vectors = MemoryMarshal.Cast<byte, Vector128<byte>>(samples);
            foreach (ref readonly var vector in vectors)
            {
                total += straightAlpha ? Weighted(vector) : Collapse(Vector128.WidenLower(vector) + Vector128.WidenUpper(vector));
            }

            samples = samples[(vectors.Length * Vector128<byte>.Count)..];
        }

        uint first = 0;
        uint second = 0;
        uint third = 0;
        uint fourth = 0;
        for (var offset = 0; offset < samples.Length; offset += ImageSize.PixelBytes)
        {
            var alpha = (uint)samples[offset + Alpha];
            var weight = straightAlpha ? alpha : 1U;
            first += samples[offset] * weight;
            second += samples[offset + 1] * weight;
            third += samples[offset + ThirdColor] * weight;
            fourth += alpha;
        }

        return total + Vector128.Create(first, second, third, fourth);
    }

    /// <summary>Accumulates four alpha-weighted pixels without multiplying the alpha channels themselves.</summary>
    /// <param name="samples">Four packed RGBA8 pixels.</param>
    /// <returns>One sum per channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Weighted(Vector128<byte> samples)
    {
        var weights = Vector128.ConditionalSelect(AlphaLanes, Vector128<byte>.One, Vector128.Shuffle(samples, AlphaShuffle));
        var lower = Vector128.WidenLower(samples) * Vector128.WidenLower(weights);
        var upper = Vector128.WidenUpper(samples) * Vector128.WidenUpper(weights);
        return Collapse(lower) + Collapse(upper);
    }

    /// <summary>Combines two groups of channels into one sum per channel.</summary>
    /// <param name="samples">Two groups of four channel values.</param>
    /// <returns>One sum for each channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Collapse(Vector128<ushort> samples) => Vector128.WidenLower(samples) + Vector128.WidenUpper(samples);

    /// <summary>Normalizes small color boxes in four lanes, retaining the exact integer rounding rule.</summary>
    /// <param name="totals">The four partial channel sums.</param>
    /// <param name="count">The number of contributing pixels.</param>
    /// <param name="output">The packed output pixel.</param>
    /// <param name="straightAlpha">Whether to remove alpha weighting.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreSmall(Vector128<uint> totals, uint count, Span<byte> output, bool straightAlpha)
    {
        if (!Vector128.IsHardwareAccelerated || count > FloatExactPixels)
        {
            Store(Widen(totals), count, output, straightAlpha);
            return;
        }

        var opacity = totals.GetElement(Alpha);
        var colorWeight = straightAlpha ? Math.Max(opacity, 1) : count;
        var weights = Vector128.Create(colorWeight, colorWeight, colorWeight, count);
        var bytes = PackedRedGreenBlueAlphaSamples.DivideRound(totals, weights);
        if (straightAlpha && bytes.GetElement(Alpha) == 0)
        {
            output.Clear();
            return;
        }

        MemoryMarshal.Write(output, PackedRedGreenBlueAlphaSamples.PackChannels(bytes));
    }

    /// <summary>Normalizes the sums using nearest-integer rounding, with ties rounded up.</summary>
    /// <param name="totals">The channel totals.</param>
    /// <param name="count">The number of contributing pixels.</param>
    /// <param name="output">The packed output pixel.</param>
    /// <param name="straightAlpha">Whether to restore unweighted color samples.</param>
    private static void Store(Vector256<ulong> totals, uint count, Span<byte> output, bool straightAlpha)
    {
        var totalAlpha = totals.GetElement(Alpha);
        var alpha = Round(totalAlpha, count);
        if (straightAlpha && alpha == 0)
        {
            output.Clear();
            return;
        }

        var divisor = straightAlpha ? totalAlpha : count;
        for (var channel = 0; channel < Alpha; channel++)
        {
            output[channel] = Round(totals.GetElement(channel), divisor);
        }

        output[Alpha] = alpha;
    }

    /// <summary>Rounds a nonnegative channel quotient to the nearest byte, with ties rounded up.</summary>
    /// <param name="sum">The accumulated samples.</param>
    /// <param name="count">The positive total weight.</param>
    /// <returns>The quantized mean.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Round(ulong sum, ulong count) => (byte)((sum + (count >> 1)) / count);
}
