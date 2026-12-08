// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes native component samples using inverse transforms and level shifting from T.800 Annex G.</summary>
internal static class Jpeg2000ComponentPixels
{
    /// <summary>Writes the signed zero or unsigned midpoint of each component for an empty tile.</summary>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="output">The positioned destination planes.</param>
    /// <param name="token">Cancels tile output.</param>
    internal static void FillEmpty(ImageSize size, scoped Jpeg2000TileOutput output, CancellationToken token)
    {
        for (var component = 0; component < output.Precisions.Length; component++)
        {
            var plane = output.Samples[(component * output.PlaneLength)..];
            FillPlane(size, output.Precisions[component], plane, output.Stride, token);
        }
    }

    /// <summary>Fills an empty reconstructed component with the Annex G level shift.</summary>
    /// <param name="size">The decoded component size.</param>
    /// <param name="precision">The sample width and signedness.</param>
    /// <param name="plane">The positioned destination.</param>
    /// <param name="stride">The number of samples between output rows.</param>
    /// <param name="token">Cancels filling.</param>
    internal static void FillPlane(ImageSize size, Jpeg2000SamplePrecision precision, Span<int> plane, int stride, CancellationToken token)
    {
        var bias = Range.Create(precision).Bias;
        if (stride == size.Width)
        {
            token.ThrowIfCancellationRequested();
            plane[..(size.Width * size.Height)].Fill(bias);
            return;
        }

        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            plane.Slice(row * stride, size.Width).Fill(bias);
        }
    }

    /// <summary>Applies any component transform in the reused tile storage before writing native samples.</summary>
    /// <typeparam name="T">The integer or floating-point synthesis sample type.</typeparam>
    /// <param name="planes">The tile's wavelet output in component order.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="transform">Whether to invert the component transform.</param>
    /// <param name="output">The positioned destination planes.</param>
    /// <param name="token">Cancels tile output.</param>
    internal static void Write<T>(Span<T> planes, ImageSize size, bool transform, scoped Jpeg2000TileOutput output, CancellationToken token)
        where T : unmanaged
    {
        var area = size.Width * size.Height;
        if (transform)
        {
            RestoreColor(planes, area, token);
        }

        for (var component = 0; component < output.Precisions.Length; component++)
        {
            var source = planes.Slice(component * area, area);
            var target = output.Samples[(component * output.PlaneLength)..];
            WritePlane(source, size, output.Precisions[component], target, output.Stride, token);
        }
    }

    /// <summary>Inverts the transform in the first three planes.</summary>
    /// <typeparam name="T">The integer or floating-point synthesis sample type.</typeparam>
    /// <param name="planes">The tile's reconstructed planes.</param>
    /// <param name="area">The number of samples in one plane.</param>
    /// <param name="token">Cancels the transform.</param>
    internal static void RestoreColor<T>(Span<T> planes, int area, CancellationToken token)
        where T : unmanaged
    {
        const int Batch = 4096;
        for (var offset = 0; offset < area; offset += Batch)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(area - offset, Batch);
            var first = planes.Slice(offset, count);
            var second = planes.Slice(area + offset, count);
            var third = planes.Slice(area + area + offset, count);
            if (typeof(T) == typeof(int))
            {
                RestoreColor(MemoryMarshal.Cast<T, int>(first), MemoryMarshal.Cast<T, int>(second), MemoryMarshal.Cast<T, int>(third));
            }
            else if (typeof(T) == typeof(double))
            {
                RestoreWideColor(MemoryMarshal.Cast<T, double>(first), MemoryMarshal.Cast<T, double>(second), MemoryMarshal.Cast<T, double>(third));
            }
            else
            {
                RestoreColor(MemoryMarshal.Cast<T, float>(first), MemoryMarshal.Cast<T, float>(second), MemoryMarshal.Cast<T, float>(third));
            }
        }
    }

    /// <summary>Writes one rectangular component to its aligned output window using the Annex G range.</summary>
    /// <typeparam name="T">The integer or floating-point synthesis sample type.</typeparam>
    /// <param name="source">The reconstructed component.</param>
    /// <param name="size">The width and height of the source window.</param>
    /// <param name="precision">The output bit depth and signedness.</param>
    /// <param name="target">The destination aligned at the first output sample.</param>
    /// <param name="stride">The width of the destination plane.</param>
    /// <param name="token">Cancels tile output.</param>
    internal static void WritePlane<T>(ReadOnlySpan<T> source, ImageSize size, Jpeg2000SamplePrecision precision, Span<int> target, int stride, CancellationToken token)
        where T : unmanaged
    {
        var range = Range.Create(precision);
        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var input = source.Slice(row * size.Width, size.Width);
            var destination = target.Slice(row * stride, size.Width);
            if (typeof(T) == typeof(int))
            {
                WriteRow(MemoryMarshal.Cast<T, int>(input), destination, range);
            }
            else
            {
                WriteRow(MemoryMarshal.Cast<T, float>(input), destination, range);
            }
        }
    }

    /// <summary>Applies the reversible component transform to a chunk of three planes.</summary>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    private static void RestoreColor(Span<int> first, Span<int> second, Span<int> third)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= first.Length - Vector128<int>.Count; index += Vector128<int>.Count)
            {
                var red = Vector128.LoadUnsafe(in first[index]);
                var green = Vector128.LoadUnsafe(in second[index]);
                var blue = Vector128.LoadUnsafe(in third[index]);
                Jpeg2000Pixels.Restore(ref red, ref green, ref blue);
                red.StoreUnsafe(ref first[index]);
                green.StoreUnsafe(ref second[index]);
                blue.StoreUnsafe(ref third[index]);
            }
        }

        for (; index < first.Length; index++)
        {
            Jpeg2000Pixels.Restore(ref first[index], ref second[index], ref third[index]);
        }
    }

    /// <summary>Applies the irreversible component transform to a chunk of three planes.</summary>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    private static void RestoreColor(Span<float> first, Span<float> second, Span<float> third)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= first.Length - Vector128<float>.Count; index += Vector128<float>.Count)
            {
                var red = Vector128.LoadUnsafe(in first[index]);
                var green = Vector128.LoadUnsafe(in second[index]);
                var blue = Vector128.LoadUnsafe(in third[index]);
                Jpeg2000Pixels.Restore(ref red, ref green, ref blue);
                red.StoreUnsafe(ref first[index]);
                green.StoreUnsafe(ref second[index]);
                blue.StoreUnsafe(ref third[index]);
            }
        }

        for (; index < first.Length; index++)
        {
            Jpeg2000Pixels.Restore(ref first[index], ref second[index], ref third[index]);
        }
    }

    /// <summary>Applies T.800 G.3.2 without rounding the high-precision channels to single precision.</summary>
    /// <param name="first">Luma, replaced with red.</param>
    /// <param name="second">Blue difference, replaced with green.</param>
    /// <param name="third">Red difference, replaced with blue.</param>
    private static void RestoreWideColor(Span<double> first, Span<double> second, Span<double> third)
    {
        const double RedChromaRed = 1.402;
        const double GreenChromaBlue = 0.34413;
        const double GreenChromaRed = 0.71414;
        const double BlueChromaBlue = 1.772;
        for (var index = 0; index < first.Length; index++)
        {
            var luma = first[index];
            var chromaBlue = second[index];
            var chromaRed = third[index];
            first[index] = luma + (RedChromaRed * chromaRed);
            second[index] = (luma - (GreenChromaBlue * chromaBlue)) - (GreenChromaRed * chromaRed);
            third[index] = luma + (BlueChromaBlue * chromaBlue);
        }
    }

    /// <summary>Clips and level-shifts a row of reversible samples.</summary>
    /// <param name="source">The centered component samples.</param>
    /// <param name="target">The restored component samples.</param>
    /// <param name="range">The clipping range and bias for this component.</param>
    private static void WriteRow(ReadOnlySpan<int> source, Span<int> target, Range range)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var minimum = Vector128.Create(range.Minimum);
            var maximum = Vector128.Create(range.Maximum);
            var bias = Vector128.Create(range.Bias);
            for (; index <= source.Length - Vector128<int>.Count; index += Vector128<int>.Count)
            {
                var samples = Vector128.LoadUnsafe(in source[index]);
                (Vector128.Clamp(samples, minimum, maximum) + bias).StoreUnsafe(ref target[index]);
            }
        }

        for (; index < source.Length; index++)
        {
            target[index] = Math.Clamp(source[index], range.Minimum, range.Maximum) + range.Bias;
        }
    }

    /// <summary>Scales and rounds normalized irreversible samples in the component's native units.</summary>
    /// <param name="source">The centered normalized samples.</param>
    /// <param name="target">The restored component samples.</param>
    /// <param name="range">The clipping range, bias and precision for this component.</param>
    private static void WriteRow(ReadOnlySpan<float> source, Span<int> target, Range range)
    {
        var minimum = (float)range.Minimum;
        var maximum = (float)range.Maximum;
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var low = Vector128.Create(minimum);
            var high = Vector128.Create(maximum);
            var bias = Vector128.Create(range.Bias);
            var scale = Vector128.Create(range.Scale);
            for (; index <= source.Length - Vector128<float>.Count; index += Vector128<float>.Count)
            {
                var samples = Vector128.LoadUnsafe(in source[index]) * scale;
                var rounded = Vector128.Round(Vector128.Clamp(samples, low, high));
                (Vector128.ConvertToInt32(rounded) + bias).StoreUnsafe(ref target[index]);
            }
        }

        for (; index < source.Length; index++)
        {
            // Adding the unsigned offset in floating point could turn a value near a rounding boundary into a tie.
            var sample = source[index] * range.Scale;
            target[index] = (int)MathF.Round(Math.Clamp(sample, minimum, maximum)) + range.Bias;
        }
    }

    /// <summary>The native component range in centered sample space and its output bias.</summary>
    /// <param name="Minimum">The lowest centered sample.</param>
    /// <param name="Maximum">The highest centered sample.</param>
    /// <param name="Bias">The output level shift for unsigned components.</param>
    /// <param name="Scale">The converter from normalized irreversible units.</param>
    private readonly record struct Range(int Minimum, int Maximum, int Bias, float Scale)
    {
        /// <summary>Builds the range from a validated component descriptor.</summary>
        /// <param name="precision">The component's bit depth and sign.</param>
        /// <returns>The bounds, bias and scale used for output.</returns>
        internal static Range Create(Jpeg2000SamplePrecision precision) =>
            new(-precision.Midpoint, precision.Midpoint - 1, precision.Signed ? 0 : precision.Midpoint, precision.LossyScale);
    }
}
