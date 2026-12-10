// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Samples one destination row of a transform from the source. The sampler is chosen once per row, and points whose whole footprint
/// is inside the image skip the edge checks and read neighbouring pixels as one load.
/// </summary>
internal static class TransformRows
{
    /// <summary>The Catmull-Rom curve's shape: the slope at each control point is half the change across it.</summary>
    private const float Tension = 0.5F;

    /// <summary>The middle of a pixel step, for rounding to the nearest pixel.</summary>
    private const double Half = 0.5;

    /// <summary>The cubic's three-halves term.</summary>
    private const float ThreeHalves = 1.5F;

    /// <summary>The cubic's five-halves term.</summary>
    private const float FiveHalves = 2.5F;

    /// <summary>The cubic's doubling term.</summary>
    private const float Twice = 2;

    /// <summary>The cubic's tripling term.</summary>
    private const float Thrice = 3;

    /// <summary>The cubic's fourfold term.</summary>
    private const float Fourfold = 4;

    /// <summary>One in the 8-bit fixed-point weights of the bilinear fast path.</summary>
    private const double FixedOne = 256;

    /// <summary>The pixels on each side of a bicubic footprint's first column beyond the next.</summary>
    private const int CubicReach = 2;

    /// <summary>Samples every pixel of a destination row.</summary>
    /// <param name="image">The source.</param>
    /// <param name="line">Where the row runs through the source.</param>
    /// <param name="sampler">How the source is read.</param>
    /// <param name="target">The destination row.</param>
    internal static void Sample(in TransformSource image, in TransformLine line, ImageSampler sampler, Span<byte> target)
    {
        switch (sampler)
        {
            case ImageSampler.Nearest:
            {
                SampleNearest(image, line, target);
                break;
            }

            case ImageSampler.Bilinear:
            {
                SampleBilinear(image, line, target);
                break;
            }

            default:
            {
                SampleBicubic(image, line, target);
                break;
            }
        }
    }

    /// <summary>Samples a row with the nearest pixel.</summary>
    /// <param name="image">The source.</param>
    /// <param name="line">The row's line.</param>
    /// <param name="target">The destination row.</param>
    private static void SampleNearest(in TransformSource image, in TransformLine line, Span<byte> target)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        var pixels = target.Length / FramePixel.Bytes;
        for (var pixel = 0; pixel < pixels; pixel++)
        {
            var column = (int)Math.Floor(line.StartX + (pixel * line.StepX) + Half);
            var row = (int)Math.Floor(line.StartY + (pixel * line.StepY) + Half);
            var word = image.Contains(column, row) ? image.Word(column, row) : 0;
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, pixel * FramePixel.Bytes), word);
        }
    }

    /// <summary>Samples a row by blending the four pixels around each point.</summary>
    /// <param name="image">The source.</param>
    /// <param name="line">The row's line.</param>
    /// <param name="target">The destination row.</param>
    private static void SampleBilinear(in TransformSource image, in TransformLine line, Span<byte> target)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        var pixels = target.Length / FramePixel.Bytes;
        var lastColumn = image.Layout.Size.Width - 1;
        var lastRow = image.Layout.Size.Height - 1;
        for (var pixel = 0; pixel < pixels; pixel++)
        {
            var x = line.StartX + (pixel * line.StepX);
            var y = line.StartY + (pixel * line.StepY);
            var left = Math.Floor(x);
            var top = Math.Floor(y);
            var column = (int)left;
            var row = (int)top;
            if ((uint)column < (uint)lastColumn && (uint)row < (uint)lastRow)
            {
                var word = image.BilinearInside(column, row, (int)Math.Round((x - left) * FixedOne), (int)Math.Round((y - top) * FixedOne));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, pixel * FramePixel.Bytes), word);
                continue;
            }

            if (column < -1 || row < -1 || column > lastColumn || row > lastRow)
            {
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, pixel * FramePixel.Bytes), 0U);
                continue;
            }

            var across = Vector128.Create((float)(x - left));
            var down = Vector128.Create((float)(y - top));
            var upper = Lerp(image.At(column, row), image.At(column + 1, row), across);
            Store(ref to, pixel, Lerp(upper, Lerp(image.At(column, row + 1), image.At(column + 1, row + 1), across), down));
        }
    }

    /// <summary>Samples a row by fitting a Catmull-Rom curve through the sixteen pixels around each point.</summary>
    /// <param name="image">The source.</param>
    /// <param name="line">The row's line.</param>
    /// <param name="target">The destination row.</param>
    private static void SampleBicubic(in TransformSource image, in TransformLine line, Span<byte> target)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        var pixels = target.Length / FramePixel.Bytes;
        var width = image.Layout.Size.Width;
        var height = image.Layout.Size.Height;
        for (var pixel = 0; pixel < pixels; pixel++)
        {
            var x = line.StartX + (pixel * line.StepX);
            var y = line.StartY + (pixel * line.StepY);
            var left = Math.Floor(x);
            var top = Math.Floor(y);
            var column = (int)left - 1;
            var row = (int)top - 1;
            if (Beyond(column, width) || Beyond(row, height))
            {
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, pixel * FramePixel.Bytes), 0U);
                continue;
            }

            var across = Weights((float)(x - left));
            var down = Weights((float)(y - top));
            var inside = Within(column, width) && Within(row, height);
            if (inside && Vector256.IsHardwareAccelerated)
            {
                Store(ref to, pixel, WideInside(image, across, down, column, row));
                continue;
            }

            var sum = Vector128<float>.Zero;
            for (var tap = 0; tap < Vector128<float>.Count; tap++)
            {
                var line4 = inside ? AcrossInside(image, across, column, row + tap) : AcrossEdge(image, across, column, row + tap);
                sum = Vector128.FusedMultiplyAdd(Vector128.Create(down.GetElement(tap)), line4, sum);
            }

            Store(ref to, pixel, sum);
        }
    }

    /// <summary>Gets whether a four-pixel footprint starting at an index lies wholly outside a side.</summary>
    /// <param name="first">The footprint's first index.</param>
    /// <param name="length">The side's length.</param>
    /// <returns>Whether every pixel of it is outside.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Beyond(int first, int length) => first <= -Vector128<float>.Count || first >= length;

    /// <summary>Gets whether a four-pixel footprint starting at an index lies wholly inside a side.</summary>
    /// <param name="first">The footprint's first index.</param>
    /// <param name="length">The side's length.</param>
    /// <returns>Whether every pixel of it is inside.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Within(int first, int length) => first >= 0 && first <= length - Vector128<float>.Count;

    /// <summary>Weights four pixels across one row, all inside the image.</summary>
    /// <param name="image">The source.</param>
    /// <param name="weights">The four weights.</param>
    /// <param name="column">The first column.</param>
    /// <param name="row">The row.</param>
    /// <returns>The weighted sum.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> AcrossInside(in TransformSource image, Vector128<float> weights, int column, int row)
    {
        var first = image.Pair(column, row);
        var second = image.Pair(column + CubicReach, row);
        var sum = Vector128.Create(weights.GetElement(0)) * first.Lower;
        sum = Vector128.FusedMultiplyAdd(Vector128.Create(weights.GetElement(1)), first.Upper, sum);
        sum = Vector128.FusedMultiplyAdd(Vector128.Create(weights.GetElement(CubicReach)), second.Lower, sum);
        return Vector128.FusedMultiplyAdd(Vector128.Create(weights.GetElement(CubicReach + 1)), second.Upper, sum);
    }

    /// <summary>
    /// Weights the sixteen pixels around a point, all inside the image, two pixels to each 256-bit operation: each row of four is
    /// one load, two multiply-adds weight it across, and one more adds it in by its weight down.
    /// </summary>
    /// <param name="image">The source.</param>
    /// <param name="across">The four weights across.</param>
    /// <param name="down">The four weights down.</param>
    /// <param name="column">The first column.</param>
    /// <param name="row">The first row.</param>
    /// <returns>The weighted sum.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> WideInside(in TransformSource image, Vector128<float> across, Vector128<float> down, int column, int row)
    {
        var firstPair = Vector256.Create(Vector128.Create(across.GetElement(0)), Vector128.Create(across.GetElement(1)));
        var secondPair = Vector256.Create(Vector128.Create(across.GetElement(CubicReach)), Vector128.Create(across.GetElement(CubicReach + 1)));
        var sum = Vector256<float>.Zero;
        for (var tap = 0; tap < Vector128<float>.Count; tap++)
        {
            var quad = image.Quad(column, row + tap);
            var line = Vector256.FusedMultiplyAdd(quad.First, firstPair, quad.Second * secondPair);
            sum = Vector256.FusedMultiplyAdd(line, Vector256.Create(down.GetElement(tap)), sum);
        }

        return sum.GetLower() + sum.GetUpper();
    }

    /// <summary>Weights four pixels across one row, reading transparent beyond the edges.</summary>
    /// <param name="image">The source.</param>
    /// <param name="weights">The four weights.</param>
    /// <param name="column">The first column.</param>
    /// <param name="row">The row.</param>
    /// <returns>The weighted sum.</returns>
    private static Vector128<float> AcrossEdge(in TransformSource image, Vector128<float> weights, int column, int row)
    {
        var sum = Vector128<float>.Zero;
        for (var tap = 0; tap < Vector128<float>.Count; tap++)
        {
            sum = Vector128.FusedMultiplyAdd(Vector128.Create(weights.GetElement(tap)), image.At(column + tap, row), sum);
        }

        return sum;
    }

    /// <summary>Rounds a pixel to bytes and writes it.</summary>
    /// <param name="to">The start of the row.</param>
    /// <param name="pixel">The pixel index.</param>
    /// <param name="value">The pixel's channels.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store(ref byte to, int pixel, Vector128<float> value)
    {
        var rounded = ResampleRows.Round(value);
        var packed = Vector128.Narrow(Vector128.Narrow(rounded, rounded), Vector128<ushort>.Zero).AsUInt32().ToScalar();
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, pixel * FramePixel.Bytes), packed);
    }

    /// <summary>Gets the four Catmull-Rom weights for a fraction between the second and third pixel.</summary>
    /// <param name="t">The fraction.</param>
    /// <returns>The weights of the four pixels, which sum to one.</returns>
    private static Vector128<float> Weights(float t)
    {
        var t2 = t * t;
        var t3 = t2 * t;
        var first = Tension * ((-t3) + (Twice * t2) - t);
        var second = (ThreeHalves * t3) - (FiveHalves * t2) + 1;
        var third = Tension * ((-Thrice * t3) + (Fourfold * t2) + t);
        return Vector128.Create(first, second, third, Tension * (t3 - t2));
    }

    /// <summary>Blends two pixels.</summary>
    /// <param name="from">The first pixel.</param>
    /// <param name="to">The second pixel.</param>
    /// <param name="amount">The share of the second.</param>
    /// <returns>The blend.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Lerp(Vector128<float> from, Vector128<float> to, Vector128<float> amount) =>
        Vector128.FusedMultiplyAdd(to - from, amount, from);
}
