// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Transforms sample lines with the irreversible 9/7 wavelet in T.800 Annex F.</summary>
internal static class Jpeg2000Wavelet97
{
    /// <summary>The first lifting coefficient in T.800 Table F.4.</summary>
    internal const float Alpha = (float)AlphaCoefficient;

    /// <summary>The second lifting coefficient in T.800 Table F.4.</summary>
    internal const float Beta = (float)BetaCoefficient;

    /// <summary>The third lifting coefficient in T.800 Table F.4.</summary>
    internal const float Gamma = (float)GammaCoefficient;

    /// <summary>The fourth lifting coefficient in T.800 Table F.4.</summary>
    internal const float Delta = (float)DeltaCoefficient;

    /// <summary>The normalization of the low-pass coefficients.</summary>
    internal const float Normalization = (float)NormalizationCoefficient;

    /// <summary>The normalization of the high-pass coefficients.</summary>
    internal const float InverseNormalization = 1F / Normalization;

    /// <summary>The first lifting coefficient without rounding to single precision.</summary>
    private const double AlphaCoefficient = -1.586134342059924;

    /// <summary>The second lifting coefficient without rounding to single precision.</summary>
    private const double BetaCoefficient = -0.052980118572961;

    /// <summary>The third lifting coefficient without rounding to single precision.</summary>
    private const double GammaCoefficient = 0.882911075530934;

    /// <summary>The fourth lifting coefficient without rounding to single precision.</summary>
    private const double DeltaCoefficient = 0.443506852043971;

    /// <summary>The low-pass normalization without rounding to single precision.</summary>
    private const double NormalizationCoefficient = 1.230174104914001;

    /// <summary>Reconstructs one packed horizontal line at its original reference-grid phase.</summary>
    /// <param name="packed">The low coefficients followed by the high coefficients, modified in place.</param>
    /// <param name="row">The interleaved output line.</param>
    /// <param name="phase">The parity of the first sample coordinate.</param>
    /// <param name="token">Cancels synthesis.</param>
    internal static void ReconstructRow(Span<float> packed, Span<float> row, int phase, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (packed.Length <= 1)
        {
            if (!packed.IsEmpty)
            {
                const float Half = 0.5F;
                row[0] = phase == 0 ? packed[0] : packed[0] * Half;
            }

            return;
        }

        var count = (packed.Length + 1 - phase) >> 1;
        var low = packed[..count];
        var high = packed[count..];
        if (phase == 0)
        {
            InverseLine(low, high);
            Jpeg2000WaveletPairs.Interleave(low, high, row);
        }
        else
        {
            InverseOddLine(low, high);
            Jpeg2000WaveletPairs.Interleave(high, low, row);
        }
    }

    /// <summary>Performs the inverse lifting steps in place, from the coarsest resolution to the finest.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="plane">The packed and dequantized subbands.</param>
    /// <param name="bounds">The component bounds on the reference grid.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="token">Cancels between rows or columns.</param>
    internal static void Reconstruct<T>(Span<T> plane, Jpeg2000Bounds bounds, int levels, CancellationToken token)
        where T : unmanaged, IFloatingPointIeee754<T>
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
            Inverse(plane, bounds, levels, scratch, token);
            return;
        }

        var rented = ArrayPool<T>.Shared.Rent(side);
        try
        {
            Inverse(plane, bounds, levels, rented.AsSpan(0, side), token);
        }
        finally
        {
            ArrayPool<T>.Shared.Return(rented);
        }
    }

    /// <summary>Analyzes one split line with its reference-grid phase (T.800 F.4.8).</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="low">The even samples, receiving the low-pass coefficients.</param>
    /// <param name="high">The odd samples, receiving the high-pass coefficients.</param>
    /// <param name="phase">The position of the first even sample.</param>
    internal static void AnalyzeLine<T>(Span<T> low, Span<T> high, int phase)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        Lift(high, low, -phase, -T.CreateTruncating(AlphaCoefficient));
        Lift(low, high, phase - 1, -T.CreateTruncating(BetaCoefficient));
        Lift(high, low, -phase, -T.CreateTruncating(GammaCoefficient));
        Lift(low, high, phase - 1, -T.CreateTruncating(DeltaCoefficient));
        var normalization = T.CreateTruncating(NormalizationCoefficient);
        Scale(low, T.One / normalization);
        Scale(high, normalization);
    }

    /// <summary>Scales one phase of the lifting filter.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="values">The samples of the low or high phase.</param>
    /// <param name="factor">The synthesis normalization factor.</param>
    internal static void Scale<T>(Span<T> values, T factor)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var scale = Vector128.Create(factor);
            for (; index <= values.Length - Vector128<T>.Count; index += Vector128<T>.Count)
            {
                (Vector128.LoadUnsafe(in values[index]) * scale).StoreUnsafe(ref values[index]);
            }
        }

        for (; index < values.Length; index++)
        {
            values[index] *= factor;
        }
    }

    /// <summary>Reconstructs one resolution rectangle at a time.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="plane">The in-place component plane.</param>
    /// <param name="bounds">The component bounds on the reference grid.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="scratch">One complete row or column of working storage.</param>
    /// <param name="token">Cancels reconstruction.</param>
    private static void Inverse<T>(Span<T> plane, Jpeg2000Bounds bounds, int levels, Span<T> scratch, CancellationToken token)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var width = bounds.Size.Width;
        for (var level = levels - 1; level >= 0; level--)
        {
            var resolution = bounds.Reduce(level);
            var size = resolution.Size;
            InverseAxis(plane, scratch[..size.Width], size.Height, new(width, 1, (int)(resolution.Left & 1)), token);
            InverseAxis(plane, scratch[..size.Height], size.Width, new(1, width, (int)(resolution.Top & 1)), token);
        }
    }

    /// <summary>Selects a synthesis loop once for an entire axis with a fixed phase.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="plane">The in-place component plane.</param>
    /// <param name="scratch">A buffer exactly as long as a line.</param>
    /// <param name="lines">The number of parallel lines.</param>
    /// <param name="layout">The line strides and position of the first low-pass sample.</param>
    /// <param name="token">Cancels between lines.</param>
    private static void InverseAxis<T>(Span<T> plane, Span<T> scratch, int lines, in Jpeg2000WaveletLines layout, CancellationToken token)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (layout.Phase == 0)
        {
            InverseLines(plane, scratch, lines, layout.LineStride, layout.SampleStride, token);
        }
        else
        {
            InverseOddLines(plane, scratch, lines, layout.LineStride, layout.SampleStride, token);
        }
    }

    /// <summary>Lifts rows or columns whose first sample is in the low-pass phase.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="plane">The in-place component plane.</param>
    /// <param name="scratch">A buffer exactly as long as a line.</param>
    /// <param name="lines">The number of parallel lines.</param>
    /// <param name="lineStride">The distance between adjacent line starts.</param>
    /// <param name="sampleStride">The spacing of samples along each line.</param>
    /// <param name="token">Cancels between lines.</param>
    private static void InverseLines<T>(Span<T> plane, Span<T> scratch, int lines, int lineStride, int sampleStride, CancellationToken token)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (scratch.Length <= 1)
        {
            return;
        }

        var split = ((scratch.Length - 1) >> 1) + 1;
        var low = scratch[..split];
        var high = scratch[split..];
        for (var line = 0; line < lines; line++)
        {
            token.ThrowIfCancellationRequested();
            var source = plane[(line * lineStride)..];
            ReadLine(source, scratch, sampleStride);
            InverseLine(low, high);
            Interleave(low, high, source, sampleStride);
        }
    }

    /// <summary>Lifts rows or columns that start in the high-pass phase (T.800 F.3.6 and F.3.8).</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="plane">The in-place component plane.</param>
    /// <param name="scratch">A buffer exactly as long as a line.</param>
    /// <param name="lines">The number of parallel lines.</param>
    /// <param name="lineStride">The distance between adjacent line starts.</param>
    /// <param name="sampleStride">The spacing of samples along each line.</param>
    /// <param name="token">Cancels between lines.</param>
    private static void InverseOddLines<T>(Span<T> plane, Span<T> scratch, int lines, int lineStride, int sampleStride, CancellationToken token)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (scratch.IsEmpty)
        {
            return;
        }

        if (scratch.Length == 1)
        {
            const double Half = 0.5;
            var half = T.CreateTruncating(Half);
            for (var line = 0; line < lines; line++)
            {
                token.ThrowIfCancellationRequested();
                plane[line * lineStride] *= half;
            }

            return;
        }

        var split = scratch.Length >> 1;
        var low = scratch[..split];
        var high = scratch[split..];
        for (var line = 0; line < lines; line++)
        {
            token.ThrowIfCancellationRequested();
            var source = plane[(line * lineStride)..];
            ReadLine(source, scratch, sampleStride);
            InverseOddLine(low, high);
            Interleave(high, low, source, sampleStride);
        }
    }

    /// <summary>Copies a packed line into a contiguous low band followed by its high band.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="source">The input line's start in the coefficient plane.</param>
    /// <param name="target">The destination scratch line.</param>
    /// <param name="stride">The distance between input samples.</param>
    private static void ReadLine<T>(ReadOnlySpan<T> source, Span<T> target, int stride)
        where T : unmanaged
    {
        if (stride == 1)
        {
            source[..target.Length].CopyTo(target);
            return;
        }

        for (var index = 0; index < target.Length; index++)
        {
            target[index] = source[index * stride];
        }
    }

    /// <summary>Applies the two normalizations and four lift steps in the order of equation F-7.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="low">The even samples of a line.</param>
    /// <param name="high">The odd samples of a line.</param>
    private static void InverseLine<T>(Span<T> low, Span<T> high)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var normalization = T.CreateTruncating(NormalizationCoefficient);
        Scale(low, normalization);
        Scale(high, T.One / normalization);
        Lift(low, high, -1, T.CreateTruncating(DeltaCoefficient));
        Lift(high, low, 0, T.CreateTruncating(GammaCoefficient));
        Lift(low, high, -1, T.CreateTruncating(BetaCoefficient));
        Lift(high, low, 0, T.CreateTruncating(AlphaCoefficient));
    }

    /// <summary>Applies the four inverse steps when the high-pass samples precede the low-pass samples.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="low">The even samples of a line with an odd origin.</param>
    /// <param name="high">The odd samples of the same line.</param>
    private static void InverseOddLine<T>(Span<T> low, Span<T> high)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var normalization = T.CreateTruncating(NormalizationCoefficient);
        Scale(low, normalization);
        Scale(high, T.One / normalization);
        Lift(low, high, 0, T.CreateTruncating(DeltaCoefficient));
        Lift(high, low, -1, T.CreateTruncating(GammaCoefficient));
        Lift(low, high, 0, T.CreateTruncating(BetaCoefficient));
        Lift(high, low, -1, T.CreateTruncating(AlphaCoefficient));
    }

    /// <summary>Applies a lift with the whole-sample symmetric edges required by T.800 F.3.7.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="values">The phase being reconstructed.</param>
    /// <param name="neighbors">The other phase, unchanged by this step.</param>
    /// <param name="offset">The first neighbor, relative to the target index.</param>
    /// <param name="coefficient">The lift coefficient to subtract.</param>
    private static void Lift<T>(Span<T> values, ReadOnlySpan<T> neighbors, int offset, T coefficient)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var index = 0;
        if (offset < 0)
        {
            values[0] -= (neighbors[0] + neighbors[0]) * coefficient;
            index = 1;
        }

        var limit = Math.Min(values.Length, neighbors.Length - offset - 1);
        if (Vector128.IsHardwareAccelerated)
        {
            var factor = Vector128.Create(coefficient);
            for (; index <= limit - Vector128<T>.Count; index += Vector128<T>.Count)
            {
                var left = Vector128.LoadUnsafe(in neighbors[index + offset]);
                var right = Vector128.LoadUnsafe(in neighbors[index + offset + 1]);
                var updated = Vector128.LoadUnsafe(in values[index]) - ((left + right) * factor);
                updated.StoreUnsafe(ref values[index]);
            }
        }

        for (; index < limit; index++)
        {
            values[index] -= (neighbors[index + offset] + neighbors[index + offset + 1]) * coefficient;
        }

        if (index < values.Length)
        {
            values[index] -= (neighbors[^1] + neighbors[^1]) * coefficient;
        }
    }

    /// <summary>Stores a synthesis line with the two phases interleaved.</summary>
    /// <typeparam name="T">The floating-point coefficient type.</typeparam>
    /// <param name="first">The phase that starts the spatial line.</param>
    /// <param name="second">The other reconstructed phase.</param>
    /// <param name="target">The start of the line in the component plane.</param>
    /// <param name="stride">The spacing of the destination samples.</param>
    private static void Interleave<T>(ReadOnlySpan<T> first, ReadOnlySpan<T> second, Span<T> target, int stride)
        where T : unmanaged
    {
        if (stride == 1)
        {
            Jpeg2000WaveletPairs.Interleave(first, second, target);
            return;
        }

        var offset = 0;
        for (var index = 0; index < second.Length; index++, offset += stride + stride)
        {
            target[offset] = first[index];
            target[offset + stride] = second[index];
        }

        if (first.Length > second.Length)
        {
            target[offset] = first[^1];
        }
    }
}
