// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reconstructs JPEG 2000 rows on demand using the separable lifting filters in T.800 F.3.</summary>
internal static class Jpeg2000WaveletRows
{
    /// <summary>The two dyadic phases of the wavelet grids.</summary>
    private const int Phases = 2;

    /// <summary>The number of vertical lifts of the reversible filter.</summary>
    private const int Steps53 = 2;

    /// <summary>The number of vertical lifts of the irreversible filter.</summary>
    private const int Steps97 = 4;

    /// <summary>Eight slots keep the seed rows live across the neighboring lifts of the 9/7 support.</summary>
    private const int SeedRows = Steps97 * Phases;

    /// <summary>Each lift changes just one parity, so its ring needs half as many slots as the seed ring.</summary>
    private const int LiftRows = SeedRows / Phases;

    /// <summary>Prepares bounded row-cache offsets for all resolutions of one component.</summary>
    /// <typeparam name="T">Integer 5/3 or floating-point 9/7 coefficients.</typeparam>
    /// <param name="bounds">The component bounds at the requested output resolution.</param>
    /// <param name="layout">One writable entry per resolution, including the coarsest.</param>
    /// <returns>The required cache, tag and line scratch sizes.</returns>
    /// <exception cref="InvalidDataException">The row cache cannot fit in one buffer.</exception>
    internal static Jpeg2000WaveletRowsCapacity Prepare<T>(Jpeg2000Bounds bounds, Span<Jpeg2000WaveletRowsResolution> layout)
        where T : unmanaged
    {
        var levels = layout.Length - 1;
        var steps = typeof(T) == typeof(float) ? Steps97 : Steps53;
        var total = 0L;
        var tags = 0;
        for (var index = 0; index < layout.Length; index++)
        {
            var resolution = bounds.Reduce(levels - index);
            var size = resolution.Size;
            var lifting = index == 0 || size.Height <= 1 ? 0 : steps;
            var slots = SeedRows + (lifting * LiftRows);
            layout[index] = new(resolution, size.Width, resolution.Reduce(1).Size.Width, (int)total, tags, lifting);
            total += (long)size.Width * slots;
            tags += slots;
            if (total > Array.MaxLength)
            {
                throw new InvalidDataException("The JPEG 2000 wavelet row cache is too large.");
            }
        }

        return new((int)total, tags, levels == 0 ? 0 : bounds.Size.Width);
    }

    /// <summary>Returns a reconstructed row that remains valid until the next call on this workspace.</summary>
    /// <typeparam name="T">Integer 5/3 or floating-point 9/7 coefficients.</typeparam>
    /// <typeparam name="TSource">The caller-owned source of dequantized subband rows.</typeparam>
    /// <param name="cache">The component's reusable row workspace.</param>
    /// <param name="source">A source that can read subband rows as the filters request them.</param>
    /// <param name="row">The absolute row coordinate at the finest retained resolution.</param>
    /// <param name="token">Cancels filter evaluation and source reads.</param>
    /// <returns>The component's reconstructed sample row before the Annex G level shift.</returns>
    internal static ReadOnlySpan<T> Read<T, TSource>(Jpeg2000WaveletRowsWorkspace<T> cache, scoped ref TSource source, uint row, CancellationToken token)
        where T : unmanaged
        where TSource : IJpeg2000WaveletRowSource<T>, allows ref struct
    {
        var level = cache.Layout.Length - 1;
        var bounds = cache.Layout[level].Bounds;
        ArgumentOutOfRangeException.ThrowIfLessThan(row, bounds.Top);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, bounds.Bottom);
        token.ThrowIfCancellationRequested();
        return Resolve(cache, ref source, level, row, cache.Layout[level].Steps, token);
    }

    /// <summary>Evaluates one node of the lifting dependency graph, retaining only nearby rows.</summary>
    /// <typeparam name="T">The coefficient type.</typeparam>
    /// <typeparam name="TSource">The type holding the coefficient backing data.</typeparam>
    /// <param name="cache">The rolling coefficient and lifting rows.</param>
    /// <param name="source">The subband reader.</param>
    /// <param name="level">The resolution index.</param>
    /// <param name="row">The absolute row coordinate.</param>
    /// <param name="step">Zero for the horizontally reconstructed seed, or the vertical lifting step.</param>
    /// <param name="token">Cancels coefficient reads.</param>
    /// <returns>The cached or newly computed row.</returns>
    private static Span<T> Resolve<T, TSource>(Jpeg2000WaveletRowsWorkspace<T> cache, scoped ref TSource source, int level, uint row, int step, CancellationToken token)
        where T : unmanaged
        where TSource : IJpeg2000WaveletRowSource<T>, allows ref struct
    {
        // Each inverse step changes one parity. The other parity reuses its previous row verbatim.
        step -= (step + (int)(row & 1) + 1) & 1;
        if (step <= 0)
        {
            return Seed(cache, ref source, level, row, token);
        }

        var layout = cache.Layout[level];
        var slot = SeedRows + ((step - 1) * LiftRows) + ((int)(row >> 1) & (LiftRows - 1));
        var result = cache.Samples.Slice(layout.Offset + (slot * layout.Width), layout.Width);
        ref var tag = ref cache.Tags[layout.TagOffset + slot];
        if (tag == row)
        {
            return result;
        }

        var current = Resolve(cache, ref source, level, row, step - 1, token);
        var previous = row == layout.Bounds.Top ? row + 1 : row - 1;
        var next = row == layout.Bounds.Bottom - 1 ? row - 1 : row + 1;
        var left = Resolve(cache, ref source, level, previous, step - 1, token);
        var right = Resolve(cache, ref source, level, next, step - 1, token);
        Lift(current, left, right, result, step, previous == next);
        tag = row;
        return result;
    }

    /// <summary>Assembles one packed coefficient row and applies the horizontal inverse filter.</summary>
    /// <typeparam name="T">The coefficient type.</typeparam>
    /// <typeparam name="TSource">The type holding the coefficient backing data.</typeparam>
    /// <param name="cache">The rolling row cache and line scratch.</param>
    /// <param name="source">The subband reader.</param>
    /// <param name="level">The resolution index.</param>
    /// <param name="row">The absolute row coordinate.</param>
    /// <param name="token">Cancels reading and filtering.</param>
    /// <returns>The row before vertical lifting.</returns>
    private static Span<T> Seed<T, TSource>(Jpeg2000WaveletRowsWorkspace<T> cache, scoped ref TSource source, int level, uint row, CancellationToken token)
        where T : unmanaged
        where TSource : IJpeg2000WaveletRowSource<T>, allows ref struct
    {
        var layout = cache.Layout[level];
        var slot = (int)row & (SeedRows - 1);
        var result = cache.Samples.Slice(layout.Offset + (slot * layout.Width), layout.Width);
        ref var tag = ref cache.Tags[layout.TagOffset + slot];
        if (tag == row)
        {
            return result;
        }

        // A cancelled source read can leave this slot partially written.
        tag = uint.MaxValue;
        if (level == 0)
        {
            source.CopyBandRow(0, Jpeg2000Tile.BandKind.Low, row, result, token);
        }
        else
        {
            SeedDetail(cache, ref source, level, row, result, token);
        }

        tag = row;
        return result;
    }

    /// <summary>Joins the two horizontal bands for one vertical phase and prepares that phase for synthesis.</summary>
    /// <typeparam name="T">The coefficient type.</typeparam>
    /// <typeparam name="TSource">The type holding the coefficient backing data.</typeparam>
    /// <param name="cache">The rolling row cache and line scratch.</param>
    /// <param name="source">The subband reader.</param>
    /// <param name="level">The current detail resolution.</param>
    /// <param name="row">The absolute row coordinate.</param>
    /// <param name="result">The row in the seed cache.</param>
    /// <param name="token">Cancels coefficient reads and horizontal filtering.</param>
    private static void SeedDetail<T, TSource>(Jpeg2000WaveletRowsWorkspace<T> cache, scoped ref TSource source, int level, uint row, scoped Span<T> result, CancellationToken token)
        where T : unmanaged
        where TSource : IJpeg2000WaveletRowSource<T>, allows ref struct
    {
        var layout = cache.Layout[level];
        var coarse = row >> 1;
        var low = (row & 1) == 0;
        var packed = cache.Line[..result.Length];
        var left = packed[..layout.LowWidth];
        var right = packed[layout.LowWidth..];
        if (low)
        {
            Resolve(cache, ref source, level - 1, coarse, cache.Layout[level - 1].Steps, token).CopyTo(left);
            source.CopyBandRow(level, Jpeg2000Tile.BandKind.Horizontal, coarse, right, token);
        }
        else
        {
            source.CopyBandRow(level, Jpeg2000Tile.BandKind.Vertical, coarse, left, token);
            source.CopyBandRow(level, Jpeg2000Tile.BandKind.Diagonal, coarse, right, token);
        }

        ReconstructSeed(packed, result, (int)(layout.Bounds.Left & 1), low, layout.Steps != 0, token);
    }

    /// <summary>Applies the horizontal filter and prepares the vertical normalization.</summary>
    /// <typeparam name="T">The coefficient type.</typeparam>
    /// <param name="packed">The packed coefficient row to lift.</param>
    /// <param name="row">The interleaved output row.</param>
    /// <param name="phase">The horizontal origin parity.</param>
    /// <param name="low">Whether the row has low vertical phase.</param>
    /// <param name="multipleRows">Whether the vertical filter has both phases.</param>
    /// <param name="token">Cancels horizontal filtering.</param>
    private static void ReconstructSeed<T>(Span<T> packed, Span<T> row, int phase, bool low, bool multipleRows, CancellationToken token)
        where T : unmanaged
    {
        if (typeof(T) == typeof(float))
        {
            var floats = MemoryMarshal.Cast<T, float>(row);
            Jpeg2000Wavelet97.ReconstructRow(MemoryMarshal.Cast<T, float>(packed), floats, phase, token);
            if (multipleRows)
            {
                Jpeg2000Wavelet97.Scale(floats, low ? Jpeg2000Wavelet97.Normalization : Jpeg2000Wavelet97.InverseNormalization);
            }
            else if (!low)
            {
                const float Half = 0.5F;
                Jpeg2000Wavelet97.Scale(floats, Half);
            }

            return;
        }

        var integers = MemoryMarshal.Cast<T, int>(row);
        Jpeg2000Wavelet.ReconstructRow(MemoryMarshal.Cast<T, int>(packed), integers, phase);
        if (!multipleRows && !low)
        {
            Halve(integers);
        }
    }

    /// <summary>Halves the isolated high-phase row specified by T.800 F.3.6.</summary>
    /// <param name="row">The isolated high-pass row.</param>
    private static void Halve(Span<int> row)
    {
        var x = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; x <= row.Length - Vector<int>.Count; x += Vector<int>.Count)
            {
                (new Vector<int>(row[x..]) >> 1).CopyTo(row[x..]);
            }
        }

        for (; x < row.Length; x++)
        {
            row[x] >>= 1;
        }
    }

    /// <summary>Applies one inverse vertical lift across the row's independent columns.</summary>
    /// <typeparam name="T">The coefficient type.</typeparam>
    /// <param name="current">The row before the lift.</param>
    /// <param name="left">The adjacent previous row.</param>
    /// <param name="right">The adjacent next row.</param>
    /// <param name="target">The updated row.</param>
    /// <param name="step">The one-based lift index.</param>
    /// <param name="mirrored">Whether both neighbor rows are the same reflected edge.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Lift<T>(ReadOnlySpan<T> current, ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> target, int step, bool mirrored)
        where T : unmanaged
    {
        if (typeof(T) == typeof(float))
        {
            var gain = step switch
            {
                1 => Jpeg2000Wavelet97.Delta,
                Steps53 => Jpeg2000Wavelet97.Gamma,
                Steps97 - 1 => Jpeg2000Wavelet97.Beta,
                _ => Jpeg2000Wavelet97.Alpha,
            };
            Lift97(MemoryMarshal.Cast<T, float>(current), MemoryMarshal.Cast<T, float>(left), MemoryMarshal.Cast<T, float>(right), MemoryMarshal.Cast<T, float>(target), gain);
            return;
        }

        Jpeg2000Wavelet.LiftSamples(MemoryMarshal.Cast<T, int>(current), MemoryMarshal.Cast<T, int>(left), MemoryMarshal.Cast<T, int>(right), MemoryMarshal.Cast<T, int>(target), step == 1, mirrored);
    }

    /// <summary>Applies a 9/7 lifting coefficient without fusing the multiply and subtract.</summary>
    /// <param name="current">The previous step's row.</param>
    /// <param name="left">The adjacent previous row.</param>
    /// <param name="right">The adjacent next row.</param>
    /// <param name="target">The updated row.</param>
    /// <param name="gain">The current lifting coefficient.</param>
    private static void Lift97(ReadOnlySpan<float> current, ReadOnlySpan<float> left, ReadOnlySpan<float> right, Span<float> target, float gain)
    {
        var x = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var scale = new Vector<float>(gain);
            for (; x <= target.Length - Vector<float>.Count; x += Vector<float>.Count)
            {
                var neighbors = new Vector<float>(left[x..]) + new Vector<float>(right[x..]);
                (new Vector<float>(current[x..]) - (neighbors * scale)).CopyTo(target[x..]);
            }
        }

        for (; x < target.Length; x++)
        {
            target[x] = current[x] - ((left[x] + right[x]) * gain);
        }
    }
}
