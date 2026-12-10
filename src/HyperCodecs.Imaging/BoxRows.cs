// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>The row steps of a running-sum box blur, in exact integer sums.</summary>
internal static class BoxRows
{
    /// <summary>Added before truncating so values round to nearest.</summary>
    private const float Half = 0.5F;

    /// <summary>Writes, for each pixel, the sum of every channel over the pixels its box covers in the row.</summary>
    /// <param name="row">The row's pixels.</param>
    /// <param name="reach">The box.</param>
    /// <param name="sums">The sums, four per pixel.</param>
    internal static void SumAcross(ReadOnlySpan<byte> row, BoxReach reach, Span<int> sums)
    {
        var width = row.Length / FramePixel.Bytes;
        ref var to = ref MemoryMarshal.GetReference(sums);
        var sum = Vector128<int>.Zero;
        var primed = Math.Min(width - 1, reach.After);
        for (var pixel = 0; pixel <= primed; pixel++)
        {
            sum += Pixel(row, pixel);
        }

        // Between the ends a pixel enters and one leaves at every step, so that run needs no bounds tests.
        var full = Math.Min(width, Math.Max(0, width - 1 - reach.After));
        var both = Math.Max(reach.Before, 0);
        var x = 0;
        for (; x < Math.Min(both, full); x++)
        {
            sum.StoreUnsafe(ref to, (nuint)(x * FramePixel.Bytes));
            sum += Pixel(row, x + 1 + reach.After);
        }

        for (; x < full; x++)
        {
            sum.StoreUnsafe(ref to, (nuint)(x * FramePixel.Bytes));
            sum += Pixel(row, x + 1 + reach.After) - Pixel(row, x - reach.Before);
        }

        for (; x < width; x++)
        {
            sum.StoreUnsafe(ref to, (nuint)(x * FramePixel.Bytes));
            if (x + 1 + reach.After < width)
            {
                sum += Pixel(row, x + 1 + reach.After);
            }

            if (x >= reach.Before)
            {
                sum -= Pixel(row, x - reach.Before);
            }
        }
    }

    /// <summary>Adds a row of sums to the column totals.</summary>
    /// <param name="totals">The column totals.</param>
    /// <param name="sums">The row's sums, the same length.</param>
    internal static void Add(Span<int> totals, ReadOnlySpan<int> sums)
    {
        ref var to = ref MemoryMarshal.GetReference(totals);
        ref var from = ref MemoryMarshal.GetReference(sums);
        var index = 0;
        for (; index <= totals.Length - Vector256<int>.Count; index += Vector256<int>.Count)
        {
            (Vector256.LoadUnsafe(ref to, (nuint)index) + Vector256.LoadUnsafe(ref from, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
        }

        for (; index < totals.Length; index++)
        {
            totals[index] += sums[index];
        }
    }

    /// <summary>Subtracts a row of sums from the column totals.</summary>
    /// <param name="totals">The column totals.</param>
    /// <param name="sums">The row's sums, the same length.</param>
    internal static void Subtract(Span<int> totals, ReadOnlySpan<int> sums)
    {
        ref var to = ref MemoryMarshal.GetReference(totals);
        ref var from = ref MemoryMarshal.GetReference(sums);
        var index = 0;
        for (; index <= totals.Length - Vector256<int>.Count; index += Vector256<int>.Count)
        {
            (Vector256.LoadUnsafe(ref to, (nuint)index) - Vector256.LoadUnsafe(ref from, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
        }

        for (; index < totals.Length; index++)
        {
            totals[index] -= sums[index];
        }
    }

    /// <summary>
    /// Divides the column totals by the pixels each box covered and rounds to bytes. An average of premultiplied pixels is premultiplied,
    /// and rounding keeps each colour no greater than its alpha.
    /// </summary>
    /// <param name="totals">The column totals, four per pixel.</param>
    /// <param name="columnScales">One over the pixels each column's box covers across.</param>
    /// <param name="rowScale">One over the rows the box covers down.</param>
    /// <param name="pixels">The result row.</param>
    internal static void Average(ReadOnlySpan<int> totals, ReadOnlySpan<float> columnScales, float rowScale, Span<byte> pixels)
    {
        ref var from = ref MemoryMarshal.GetReference(totals);
        ref var scales = ref MemoryMarshal.GetReference(columnScales);
        ref var to = ref MemoryMarshal.GetReference(pixels);
        var width = columnScales.Length;
        var x = 0;
        for (; x <= width - FramePixel.Bytes; x += FramePixel.Bytes)
        {
            var first = Scaled(ref from, ref scales, x, rowScale);
            var second = Scaled(ref from, ref scales, x + 1, rowScale);
            var third = Scaled(ref from, ref scales, x + FramePixel.AlphaIndex - 1, rowScale);
            var fourth = Scaled(ref from, ref scales, x + FramePixel.AlphaIndex, rowScale);
            Vector128.Narrow(Vector128.Narrow(first, second), Vector128.Narrow(third, fourth)).StoreUnsafe(ref to, (nuint)(x * FramePixel.Bytes));
        }

        for (; x < width; x++)
        {
            var pixel = Scaled(ref from, ref scales, x, rowScale);
            for (var channel = 0; channel < FramePixel.Bytes; channel++)
            {
                pixels[(x * FramePixel.Bytes) + channel] = (byte)pixel.GetElement(channel);
            }
        }
    }

    /// <summary>Divides one pixel's totals and rounds them.</summary>
    /// <param name="totals">The first total.</param>
    /// <param name="scales">The first column scale.</param>
    /// <param name="x">The pixel.</param>
    /// <param name="rowScale">One over the rows covered.</param>
    /// <returns>The rounded channels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Scaled(ref int totals, ref float scales, int x, float rowScale)
    {
        var total = Vector128.ConvertToSingle(Vector128.LoadUnsafe(ref totals, (nuint)(x * FramePixel.Bytes)));

        // The average is within 0 to 255, so the platform's own conversion is exact without saturating fix-ups.
        return Vector128.ConvertToInt32Native((total * Vector128.Create(Unsafe.Add(ref scales, x) * rowScale)) + Vector128.Create(Half)).AsUInt32();
    }

    /// <summary>Widens one pixel's four bytes to four integer lanes.</summary>
    /// <param name="row">The row.</param>
    /// <param name="pixel">The pixel.</param>
    /// <returns>The channels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Pixel(ReadOnlySpan<byte> row, int pixel) =>
        Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(MemoryMarshal.Read<uint>(row[(pixel * FramePixel.Bytes)..])).AsByte())).AsInt32();
}
