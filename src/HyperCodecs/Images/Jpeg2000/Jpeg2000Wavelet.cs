// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reconstructs the 5/3 reversible wavelet of T.800 Annex F.</summary>
internal static class Jpeg2000Wavelet
{
    /// <summary>Reconstructs one packed horizontal line at its original reference-grid phase.</summary>
    /// <param name="packed">The low coefficients followed by the high coefficients, modified in place.</param>
    /// <param name="row">The interleaved output line.</param>
    /// <param name="phase">The parity of the first sample coordinate.</param>
    internal static void ReconstructRow(Span<int> packed, Span<int> row, int phase)
    {
        if (packed.Length <= 1)
        {
            if (!packed.IsEmpty)
            {
                row[0] = packed[0] >> phase;
            }

            return;
        }

        var lowCount = (packed.Length + 1 - phase) >> 1;
        var low = packed[..lowCount];
        var high = packed[lowCount..];
        LiftPhase(low, high, phase - 1, true);
        LiftPhase(high, low, -phase, false);
        if (phase == 0)
        {
            Jpeg2000WaveletPairs.Interleave(low, high, row);
        }
        else
        {
            Jpeg2000WaveletPairs.Interleave(high, low, row);
        }
    }

    /// <summary>Updates independent 5/3 samples after their two neighbors have been located.</summary>
    /// <param name="current">The previous lifting state.</param>
    /// <param name="left">The first neighbor per sample.</param>
    /// <param name="right">The second neighbor per sample.</param>
    /// <param name="target">The updated samples. It can overlap the current row exactly.</param>
    /// <param name="low">Whether this lift updates the low phase.</param>
    /// <param name="mirrored">Whether both neighbors are the same reflected row.</param>
    internal static void LiftSamples(ReadOnlySpan<int> current, ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> target, bool low, bool mirrored)
    {
        var filter = IntegerLift.Create(low, mirrored);
        var x = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var bias = new Vector<int>(filter.Bias);
            for (; x <= target.Length - Vector<int>.Count; x += Vector<int>.Count)
            {
                var neighbors = new Vector<int>(left[x..]);
                if (!filter.Mirrored)
                {
                    neighbors += new Vector<int>(right[x..]);
                }

                var adjustment = (neighbors + bias) >> filter.Shift;
                var samples = new Vector<int>(current[x..]);
                (filter.Low ? samples - adjustment : samples + adjustment).CopyTo(target[x..]);
            }
        }

        for (; x < target.Length; x++)
        {
            var neighbors = filter.Mirrored ? left[x] : left[x] + right[x];
            var adjustment = (neighbors + filter.Bias) >> filter.Shift;
            target[x] = filter.Low ? current[x] - adjustment : current[x] + adjustment;
        }
    }

    /// <summary>Reconstructs the plane from its packed subbands, finest resolution last.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The coefficients, then the reconstructed sample plane.</param>
    /// <param name="bounds">The tile bounds on the reference grid.</param>
    /// <param name="levels">The number of decompositions to reconstruct.</param>
    /// <param name="token">Cancels reconstruction.</param>
    internal static void Reconstruct<T>(Span<T> plane, Jpeg2000Bounds bounds, int levels, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (levels == 0)
        {
            return;
        }

        const int StackSide = 128;
        var size = bounds.Size;
        var side = Math.Max(size.Width, size.Height);
        if (side <= StackSide)
        {
            Span<T> scratch = stackalloc T[StackSide];
            Reconstruct(plane, bounds, levels, scratch, token);
            return;
        }

        var rented = ArrayPool<T>.Shared.Rent(side);
        try
        {
            Reconstruct(plane, bounds, levels, rented.AsSpan(0, side), token);
        }
        finally
        {
            ArrayPool<T>.Shared.Return(rented);
        }
    }

    /// <summary>Lifts one half of a split line, reflecting its first and last samples when needed.</summary>
    /// <param name="values">The phase to update.</param>
    /// <param name="neighbors">The other phase in the line.</param>
    /// <param name="offset">The first neighbor relative to the current sample.</param>
    /// <param name="low">Whether the low phase is being updated.</param>
    private static void LiftPhase(Span<int> values, ReadOnlySpan<int> neighbors, int offset, bool low)
    {
        var first = -offset;
        var limit = Math.Min(values.Length, neighbors.Length - offset - 1);
        if (first != 0)
        {
            values[0] = Reflect(values[0], neighbors[0], low);
        }

        if (limit < values.Length)
        {
            values[^1] = Reflect(values[^1], neighbors[^1], low);
        }

        var length = limit - first;
        var interior = values.Slice(first, length);
        LiftSamples(interior, neighbors[..length], neighbors.Slice(1, length), interior, low, mirrored: false);
    }

    /// <summary>Applies a 5/3 lift with a single whole-sample reflected neighbor.</summary>
    /// <param name="value">The current phase's sample.</param>
    /// <param name="neighbor">The reflected sample.</param>
    /// <param name="low">Whether this lift updates the low phase.</param>
    /// <returns>The updated edge sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Reflect(int value, int neighbor, bool low) => low ? value - ((neighbor + 1) >> 1) : value + neighbor;

    /// <summary>Reuses one line of scratch space for every row and column.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The component plane in packed subband order.</param>
    /// <param name="bounds">The tile bounds on the reference grid.</param>
    /// <param name="levels">The number of dyadic decompositions.</param>
    /// <param name="scratch">Space for one complete row or column.</param>
    /// <param name="token">Cancels reconstruction.</param>
    private static void Reconstruct<T>(Span<T> plane, Jpeg2000Bounds bounds, int levels, Span<T> scratch, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        var width = bounds.Size.Width;
        for (var reduce = levels - 1; reduce >= 0; reduce--)
        {
            token.ThrowIfCancellationRequested();
            var resolution = bounds.Reduce(reduce);
            var size = resolution.Size;
            ReconstructLines(plane, scratch[..size.Width], size.Height, new(width, 1, (int)(resolution.Left & 1)));
            ReconstructLines(plane, scratch[..size.Height], size.Width, new(1, width, (int)(resolution.Top & 1)));
        }
    }

    /// <summary>Interleaves and lifts each row or column in a single resolution rectangle.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="plane">The in-place coefficient plane.</param>
    /// <param name="scratch">The temporary space for one line.</param>
    /// <param name="lines">The number of parallel lines.</param>
    /// <param name="layout">The line strides and position of the first low-pass sample.</param>
    private static void ReconstructLines<T>(Span<T> plane, Span<T> scratch, int lines, in Jpeg2000WaveletLines layout)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (scratch.Length <= 1)
        {
            if (scratch.Length == 1 && layout.Phase != 0)
            {
                // T.800 F.3.6 halves an isolated high-pass coefficient at an odd coordinate.
                for (var line = 0; line < lines; line++)
                {
                    plane[line * layout.LineStride] >>= 1;
                }
            }

            return;
        }

        for (var line = 0; line < lines; line++)
        {
            var start = line * layout.LineStride;
            Interleave(plane[start..], scratch, layout.SampleStride, layout.Phase);
            Lift(scratch, layout.Phase);
            for (var index = 0; index < scratch.Length; index++)
            {
                plane[start + (index * layout.SampleStride)] = scratch[index];
            }
        }
    }

    /// <summary>Interleaves a line's low and high bands.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="packed">The low band followed by the high band.</param>
    /// <param name="samples">The temporary interleaved samples.</param>
    /// <param name="stride">The input distance between coefficients.</param>
    /// <param name="phase">The parity of the line origin.</param>
    private static void Interleave<T>(ReadOnlySpan<T> packed, Span<T> samples, int stride, int phase)
        where T : unmanaged, IBinaryInteger<T>
    {
        const int Step = 2;
        var pairs = samples.Length / Step;
        var lowCount = (samples.Length + 1 - phase) / Step;
        for (var index = 0; index < pairs; index++)
        {
            samples[(index * Step) + phase] = packed[index * stride];
            samples[(index * Step) + (phase ^ 1)] = packed[(lowCount + index) * stride];
        }

        if ((samples.Length & 1) != 0)
        {
            samples[^1] = packed[((phase == 0 ? lowCount : samples.Length) - 1) * stride];
        }
    }

    /// <summary>Applies inverse update and prediction with symmetric edge extension.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="samples">The interleaved samples.</param>
    /// <param name="phase">The position of the first low-pass sample.</param>
    private static void Lift<T>(Span<T> samples, int phase)
        where T : unmanaged, IBinaryInteger<T>
    {
        const int Step = 2;
        var bias = T.One + T.One;
        var last = samples.Length - 1;
        var endsOnLow = (last & 1) == phase;
        if (phase == 0)
        {
            samples[0] -= (samples[1] + T.One) >> 1;
        }

        if (endsOnLow)
        {
            samples[last] -= (samples[last - 1] + T.One) >> 1;
        }

        for (var index = Step - phase; index < last; index += Step)
        {
            samples[index] -= (samples[index - 1] + samples[index + 1] + bias) >> Step;
        }

        if (phase != 0)
        {
            samples[0] += samples[1];
        }

        for (var sampleIndex = phase + 1; sampleIndex < last; sampleIndex += Step)
        {
            samples[sampleIndex] += (samples[sampleIndex - 1] + samples[sampleIndex + 1]) >> 1;
        }

        if (!endsOnLow)
        {
            samples[last] += samples[last - 1];
        }
    }

    /// <summary>The shared arithmetic of the vector and scalar integer lifts.</summary>
    /// <param name="Low">Whether to subtract the adjustment for the low phase.</param>
    /// <param name="Mirrored">Whether to read only one reflected neighbor.</param>
    /// <param name="Bias">The update's rounding bias.</param>
    /// <param name="Shift">The arithmetic right shift.</param>
    private readonly record struct IntegerLift(bool Low, bool Mirrored, int Bias, int Shift)
    {
        /// <summary>Selects the exact rounding for the interior or the symmetric edge.</summary>
        /// <param name="low">Whether to update the low phase.</param>
        /// <param name="mirrored">Whether the neighbors are reflected onto one sample.</param>
        /// <returns>The integer filter parameters.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static IntegerLift Create(bool low, bool mirrored)
        {
            const int InteriorUpdate = 2;
            if (!low)
            {
                return new(false, mirrored, 0, mirrored ? 0 : 1);
            }

            var rounding = mirrored ? 1 : InteriorUpdate;
            return new(true, mirrored, rounding, rounding);
        }
    }
}
