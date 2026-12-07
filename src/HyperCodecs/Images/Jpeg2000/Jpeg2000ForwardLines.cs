// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Splits a spatial line into low- and high-pass phases before analysis lifting.</summary>
internal static class Jpeg2000ForwardLines
{
    /// <summary>Applies T.800 F.4.8 analysis to columns then rows at each resolution.</summary>
    /// <typeparam name="T">A signed integer for reversible 5/3 or floating point for irreversible 9/7.</typeparam>
    /// <param name="plane">The level-shifted samples, transformed in place.</param>
    /// <param name="bounds">The absolute component tile bounds.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="scratch">Storage for the longest axis.</param>
    /// <param name="token">Cancels between filter lines.</param>
    internal static void Decompose<T>(Span<T> plane, Jpeg2000Bounds bounds, int levels, Span<T> scratch, CancellationToken token)
        where T : unmanaged, INumber<T>
    {
        var stride = bounds.Size.Width;
        for (var level = 0; level < levels; level++)
        {
            var current = bounds.Reduce(level);
            if (!current.HasSamples)
            {
                return;
            }

            var size = current.Size;
            Transform(plane, scratch[..size.Height], size.Width, new(1, stride, (int)(current.Top & 1)), token);
            Transform(plane, scratch[..size.Width], size.Height, new(stride, 1, (int)(current.Left & 1)), token);
        }
    }

    /// <summary>Packs the even absolute samples followed by the odd absolute samples (T.800 B.5).</summary>
    /// <typeparam name="T">The coefficient representation.</typeparam>
    /// <param name="source">The start of the spatial line.</param>
    /// <param name="low">The storage for the low-pass phase.</param>
    /// <param name="high">The storage for the high-pass phase.</param>
    /// <param name="stride">The distance between samples in the original plane.</param>
    /// <param name="phase">The position of the first even sample.</param>
    private static void Split<T>(ReadOnlySpan<T> source, Span<T> low, Span<T> high, int stride, int phase)
        where T : unmanaged
    {
        var step = stride + stride;
        var packed = stride == 1 && Vector128.IsHardwareAccelerated ? SplitVectors(source, low, high, phase) : 0;
        for (var index = packed; index < high.Length; index++)
        {
            high[index] = source[(index * step) + ((1 - phase) * stride)];
        }

        for (var index = packed; index < low.Length; index++)
        {
            low[index] = source[(index * step) + (phase * stride)];
        }
    }

    /// <summary>Writes a packed coefficient line back to the plane.</summary>
    /// <typeparam name="T">The coefficient representation.</typeparam>
    /// <param name="source">The transformed low- and high-pass phases.</param>
    /// <param name="destination">The start of the destination line.</param>
    /// <param name="stride">The distance between samples.</param>
    private static void Store<T>(ReadOnlySpan<T> source, Span<T> destination, int stride)
        where T : unmanaged
    {
        if (stride == 1)
        {
            source.CopyTo(destination);
            return;
        }

        for (var index = 0; index < source.Length; index++)
        {
            destination[index * stride] = source[index];
        }
    }

    /// <summary>Transforms all lines along one axis with the same phase.</summary>
    /// <typeparam name="T">The selected coefficient representation.</typeparam>
    /// <param name="plane">The spatial or partly transformed coefficients.</param>
    /// <param name="scratch">A buffer exactly as long as a line.</param>
    /// <param name="lines">The number of parallel lines.</param>
    /// <param name="layout">The line and sample strides and phase.</param>
    /// <param name="token">Cancels between filter lines.</param>
    private static void Transform<T>(Span<T> plane, Span<T> scratch, int lines, in Jpeg2000WaveletLines layout, CancellationToken token)
        where T : unmanaged, INumber<T>
    {
        if (scratch.Length == 1)
        {
            if (layout.Phase != 0)
            {
                for (var line = 0; line < lines; line++)
                {
                    token.ThrowIfCancellationRequested();
                    ref var value = ref plane[line * layout.LineStride];
                    value += value;
                }
            }

            return;
        }

        var split = (scratch.Length + 1 - layout.Phase) >> 1;
        var low = scratch[..split];
        var high = scratch[split..];
        for (var line = 0; line < lines; line++)
        {
            token.ThrowIfCancellationRequested();
            var source = plane[(line * layout.LineStride)..];
            Split(source, low, high, layout.SampleStride, layout.Phase);
            if (typeof(T) == typeof(float))
            {
                Jpeg2000Wavelet97.AnalyzeLine(MemoryMarshal.Cast<T, float>(low), MemoryMarshal.Cast<T, float>(high), layout.Phase);
            }
            else if (typeof(T) == typeof(double))
            {
                Jpeg2000Wavelet97.AnalyzeLine(MemoryMarshal.Cast<T, double>(low), MemoryMarshal.Cast<T, double>(high), layout.Phase);
            }
            else
            {
                Jpeg2000Forward53Grid.Lift(low, high, layout.Phase);
            }

            Store(scratch, source, layout.SampleStride);
        }
    }

    /// <summary>Deinterleaves complete vector groups from a contiguous row.</summary>
    /// <typeparam name="T">The integer or floating-point coefficient type.</typeparam>
    /// <param name="source">The spatial samples.</param>
    /// <param name="low">The low phase.</param>
    /// <param name="high">The high phase.</param>
    /// <param name="phase">The position of the first low sample.</param>
    /// <returns>The number of separated pairs.</returns>
    private static int SplitVectors<T>(ReadOnlySpan<T> source, Span<T> low, Span<T> high, int phase)
        where T : unmanaged
    {
        var firstPhase = phase == 0 ? low : high;
        var secondPhase = phase == 0 ? high : low;
        var lanes = Vector128<T>.Count;
        var limit = Math.Min(low.Length, high.Length) - lanes;
        var index = 0;
        for (; index <= limit; index += lanes)
        {
            var position = index + index;
            var left = Vector128.LoadUnsafe(in source[position]).AsByte();
            var right = Vector128.LoadUnsafe(in source[position + lanes]).AsByte();
            VectorUnzip.Separate(left, right, Unsafe.SizeOf<T>(), out var even, out var odd);
            even.As<byte, T>().StoreUnsafe(ref firstPhase[index]);
            odd.As<byte, T>().StoreUnsafe(ref secondPhase[index]);
        }

        return index;
    }
}
