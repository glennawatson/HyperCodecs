// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Maps native floating-point samples to the integer grid from FITS Tiled Image Compression section 4.</summary>
internal static class FitsQuantizedTileEncoder
{
    /// <summary>The fixed ZBLANK value in files written by this encoder.</summary>
    internal const int Undefined = FitsQuantizedSamples.ExactZero;

    /// <summary>The first integer not reserved for either exact zero or undefined values.</summary>
    private const int MinimumRegularValue = FitsQuantizedSamples.CompatibleZero + 1;

    /// <summary>The correction that centres subtractive dither noise.</summary>
    private const double HalfStep = 0.5;

    /// <summary>The largest batch between cancellation checks.</summary>
    private const int Batch = 4096;

    /// <summary>Tries to encode an entire tile with the requested grid spacing.</summary>
    /// <param name="source">The original binary32 or binary64 tile in native order.</param>
    /// <param name="target">The equally sized sequence of native signed 32-bit words.</param>
    /// <param name="width">The original sample width in bytes.</param>
    /// <param name="options">The step and dither configuration.</param>
    /// <param name="row">The zero-based position in the complete binary table.</param>
    /// <param name="token">Cancels scanning and quantizing.</param>
    /// <param name="zero">The zero point to store alongside a successful tile.</param>
    /// <returns>False if the tile must use the lossless fallback.</returns>
    internal static bool TryEncode(ReadOnlySpan<byte> source, Span<int> target, int width, FitsQuantizedEncodingOptions options, int row, CancellationToken token, out double zero) =>
        width == sizeof(float)
            ? TryEncode(MemoryMarshal.Cast<byte, float>(source), target, options, row, token, out zero)
            : TryEncode(MemoryMarshal.Cast<byte, double>(source), target, options, row, token, out zero);

    /// <summary>Uses the midpoint of the finite range to give both ends room on the signed grid.</summary>
    /// <typeparam name="T">The original sample type.</typeparam>
    /// <param name="source">The original tile in native order.</param>
    /// <param name="target">The native integer tile, including any reserved values.</param>
    /// <param name="options">The step and dither configuration.</param>
    /// <param name="row">The absolute tile row number.</param>
    /// <param name="token">Cancels scanning and quantizing.</param>
    /// <param name="zero">The selected midpoint, or zero for an all-NaN tile.</param>
    /// <returns>False if a sample cannot be represented in the grid.</returns>
    private static bool TryEncode<T>(ReadOnlySpan<T> source, Span<int> target, FitsQuantizedEncodingOptions options, int row, CancellationToken token, out double zero)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!TryFindZero(source, token, out zero))
        {
            return false;
        }

        var dithered = options.DitherSeed != 0;
        var cursor = dithered ? FitsDither.Start(row, options.DitherSeed) : default;
        var grid = new EncodingGrid(options, zero);
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var noise = dithered ? cursor.Remaining : [];
            var count = Math.Min(Math.Min(source.Length, Batch), dithered ? noise.Length : Batch);
            if (!TryEncodeRun(source[..count], target[..count], dithered ? noise[..count] : [], grid))
            {
                return false;
            }

            source = source[count..];
            target = target[count..];
            cursor = dithered ? cursor.Advance(count) : default;
        }

        return true;
    }

    /// <summary>Finds finite sample extrema without interpreting NaNs as numeric values.</summary>
    /// <typeparam name="T">The original sample type.</typeparam>
    /// <param name="source">The original tile.</param>
    /// <param name="token">Cancels the scan.</param>
    /// <param name="zero">The safe midpoint when the tile can be quantized.</param>
    /// <returns>False if an infinity requires lossless storage.</returns>
    private static bool TryFindZero<T>(ReadOnlySpan<T> source, CancellationToken token, out double zero)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var minimum = T.PositiveInfinity;
        var maximum = T.NegativeInfinity;
        for (var offset = 0; offset < source.Length; offset += Batch)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(Batch, source.Length - offset);
            IncludeExtrema(source.Slice(offset, count), ref minimum, ref maximum);
        }

        zero = 0;
        if (T.IsNegativeInfinity(minimum) || T.IsPositiveInfinity(maximum))
        {
            return false;
        }

        if (!T.IsPositiveInfinity(minimum))
        {
            zero = (double.CreateTruncating(minimum) * HalfStep) + (double.CreateTruncating(maximum) * HalfStep);
        }

        return true;
    }

    /// <summary>Reduces a batch without treating a NaN lane as the tile minimum or maximum.</summary>
    /// <typeparam name="T">The original floating-point type.</typeparam>
    /// <param name="samples">The batch to scan.</param>
    /// <param name="minimum">The minimum across earlier batches.</param>
    /// <param name="maximum">The maximum across earlier batches.</param>
    private static void IncludeExtrema<T>(ReadOnlySpan<T> samples, ref T minimum, ref T maximum)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (Vector.IsHardwareAccelerated && samples.Length >= Vector<T>.Count)
        {
            samples = IncludeExtremaVectors(samples, ref minimum, ref maximum);
        }

        foreach (var sample in samples)
        {
            minimum = T.MinNumber(minimum, sample);
            maximum = T.MaxNumber(maximum, sample);
        }
    }

    /// <summary>Reduces the full vectors in one batch, leaving the tail to the caller.</summary>
    /// <typeparam name="T">The original floating-point type.</typeparam>
    /// <param name="samples">The batch to scan.</param>
    /// <param name="minimum">The minimum across earlier batches.</param>
    /// <param name="maximum">The maximum across earlier batches.</param>
    /// <returns>The remainder following the last full vector.</returns>
    private static ReadOnlySpan<T> IncludeExtremaVectors<T>(ReadOnlySpan<T> samples, scoped ref T minimum, scoped ref T maximum)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var low = new Vector<T>(minimum);
        var high = new Vector<T>(maximum);
        var width = Vector<T>.Count;
        var count = samples.Length - (samples.Length % width);
        foreach (var values in MemoryMarshal.Cast<T, Vector<T>>(samples[..count]))
        {
            low = Vector.MinNumber(low, values);
            high = Vector.MaxNumber(high, values);
        }

        for (var lane = 0; lane < width; lane++)
        {
            minimum = T.MinNumber(minimum, low[lane]);
            maximum = T.MaxNumber(maximum, high[lane]);
        }

        return samples[count..];
    }

    /// <summary>Quantizes a contiguous batch, keeping the reserved values out of the normal grid.</summary>
    /// <typeparam name="T">The original sample type.</typeparam>
    /// <param name="source">The batch of original samples.</param>
    /// <param name="target">The destination integers.</param>
    /// <param name="noise">The corresponding noise sequence when enabled.</param>
    /// <param name="grid">The coordinates and dither options for the tile.</param>
    /// <returns>False when a quantized value or its reconstruction would overflow.</returns>
    private static bool TryEncodeRun<T>(ReadOnlySpan<T> source, Span<int> target, ReadOnlySpan<float> noise, EncodingGrid grid)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        for (var index = 0; index < source.Length; index++)
        {
            var sample = source[index];
            if (T.IsNaN(sample))
            {
                target[index] = Undefined;
                continue;
            }

            if (grid.Options.PreserveZero && T.IsZero(sample))
            {
                target[index] = FitsQuantizedSamples.CompatibleZero;
                continue;
            }

            var correction = noise.IsEmpty ? 0 : (double)noise[index] - HalfStep;
            var raw = (double.CreateTruncating(sample) - grid.Zero) / grid.Options.Step;
            var rounded = Math.Round(raw + correction, MidpointRounding.AwayFromZero);
            if (rounded is < MinimumRegularValue or > int.MaxValue || !T.IsFinite(T.CreateTruncating(((rounded - correction) * grid.Options.Step) + grid.Zero)))
            {
                return false;
            }

            target[index] = (int)rounded;
        }

        return true;
    }

    /// <summary>The chosen grid and its dither options.</summary>
    /// <param name="Options">The step and dither configuration.</param>
    /// <param name="Zero">The tile's origin in original sample units.</param>
    private readonly record struct EncodingGrid(FitsQuantizedEncodingOptions Options, double Zero);
}
