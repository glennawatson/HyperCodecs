// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>
/// The source pixels and weights for each result pixel along one axis, worked out once per call in arrays from the shared pool.
/// The one owner disposes it once, which returns the arrays; copies share the arrays and must not be disposed.
/// </summary>
/// <param name="Length">The result length.</param>
/// <param name="Taps">The weight slots per result pixel, the most source pixels any result pixel uses.</param>
/// <param name="Indices">The first source pixel of each result pixel, then the number of source pixels of each.</param>
/// <param name="WeightSlots">The weights, <paramref name="Taps"/> slots per result pixel, each run summing to one.</param>
[DebuggerDisplay("ResampleAxis Length {Length}, Taps {Taps}, Indices {Indices}, WeightSlots {WeightSlots}")]
internal readonly record struct ResampleAxis(int Length, int Taps, int[] Indices, float[] WeightSlots) : IDisposable
{
    /// <summary>The centre of a pixel from its leading edge.</summary>
    private const double PixelCentre = 0.5;

    /// <summary>Gets the first source pixel of each result pixel.</summary>
    internal ReadOnlySpan<int> Starts => Indices.AsSpan(0, Length);

    /// <summary>Gets the number of source pixels of each result pixel.</summary>
    internal ReadOnlySpan<int> Counts => Indices.AsSpan(Length, Length);

    /// <summary>Gets the weights, <see cref="Taps"/> slots per result pixel.</summary>
    internal ReadOnlySpan<float> Weights => WeightSlots.AsSpan(0, Length * Taps);

    /// <inheritdoc/>
    public void Dispose()
    {
        ArrayPool<int>.Shared.Return(Indices);
        ArrayPool<float>.Shared.Return(WeightSlots);
    }

    /// <summary>Works out the weights for one axis. Source pixels past either edge are left out and the rest renormalised, so edges do not darken.</summary>
    /// <param name="source">The source length.</param>
    /// <param name="result">The result length.</param>
    /// <param name="kernel">The curve.</param>
    /// <returns>The axis, which the caller disposes once.</returns>
    internal static ResampleAxis Create(int source, int result, ImageResampleKernel kernel)
    {
        var scale = (double)source / result;

        // Reducing widens the curve so every source pixel contributes; enlarging keeps it at its own size.
        var stretch = Math.Max(1, scale);
        var radius = ResampleKernels.Radius(kernel) * stretch;
        var taps = Math.Min(source, (int)Math.Ceiling(radius + radius) + 1);
        var axis = new ResampleAxis(result, taps, ArrayPool<int>.Shared.Rent(checked(result + result)), ArrayPool<float>.Shared.Rent(checked(result * taps)));
        for (var index = 0; index < result; index++)
        {
            axis.Fill(index, source, new((index + PixelCentre) * scale, radius, stretch, kernel));
        }

        return axis;
    }

    /// <summary>
    /// Builds a same-size axis from one symmetric table of weights centred on each pixel. Near an edge the weights past it are left out
    /// and the rest renormalised, so blurring does not darken or fade the border.
    /// </summary>
    /// <param name="length">The axis length.</param>
    /// <param name="table">The weights for offsets from minus the reach to plus the reach, an odd number of them.</param>
    /// <returns>The axis, which the caller disposes once.</returns>
    internal static ResampleAxis CreateCentred(int length, ReadOnlySpan<double> table)
    {
        var reach = table.Length >> 1;
        var taps = Math.Min(length, table.Length);
        var axis = new ResampleAxis(length, taps, ArrayPool<int>.Shared.Rent(checked(length + length)), ArrayPool<float>.Shared.Rent(checked(length * taps)));
        for (var index = 0; index < length; index++)
        {
            var first = Math.Max(0, index - reach);
            var last = Math.Min(length - 1, index + reach);
            var weights = axis.WeightSlots.AsSpan(index * taps, last - first + 1);
            double total = 0;
            for (var pixel = first; pixel <= last; pixel++)
            {
                var weight = table[pixel - index + reach];
                weights[pixel - first] = (float)weight;
                total += weight;
            }

            Normalise(weights, total);
            axis.Indices[index] = first;
            axis.Indices[length + index] = weights.Length;
        }

        return axis;
    }

    /// <summary>Scales weights to sum to one, or makes the run a plain average if they cancel out.</summary>
    /// <param name="weights">The weights.</param>
    /// <param name="total">Their sum.</param>
    private static void Normalise(Span<float> weights, double total)
    {
        if (Math.Abs(total) < double.Epsilon)
        {
            weights.Fill(1F / weights.Length);
            return;
        }

        var factor = (float)(1 / total);
        for (var tap = 0; tap < weights.Length; tap++)
        {
            weights[tap] *= factor;
        }
    }

    /// <summary>Works out the source run and weights of one result pixel.</summary>
    /// <param name="index">The result pixel.</param>
    /// <param name="source">The source length.</param>
    /// <param name="curve">The result pixel's centre and the scaled curve.</param>
    private void Fill(int index, int source, in ResampleCurve curve)
    {
        var (centre, radius, stretch, kernel) = curve;
        var first = Math.Max(0, (int)Math.Floor(centre - radius - PixelCentre) + 1);
        var last = Math.Min(source - 1, (int)Math.Ceiling(centre + radius - PixelCentre) - 1);

        // A box narrower than a pixel can miss every centre; fall back to the nearest pixel.
        if (last < first)
        {
            first = Math.Clamp((int)Math.Floor(centre), 0, source - 1);
            last = first;
        }

        last = Math.Min(last, first + Taps - 1);
        var weights = WeightSlots.AsSpan(index * Taps, Taps);
        double total = 0;
        for (var pixel = first; pixel <= last; pixel++)
        {
            var weight = ResampleKernels.Weight(kernel, (pixel + PixelCentre - centre) / stretch);
            weights[pixel - first] = (float)weight;
            total += weight;
        }

        var count = last - first + 1;
        Normalise(weights[..count], total);
        Indices[index] = first;
        Indices[Length + index] = count;
    }
}
