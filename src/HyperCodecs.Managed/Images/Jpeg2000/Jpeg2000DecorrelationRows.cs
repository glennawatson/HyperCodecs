// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Row kernels for the Annex J matrix: widening, multiply-accumulate and range conversion.</summary>
/// <remarks>Products and sums are rounded separately, never fused, so every processor produces the same samples.</remarks>
internal static class Jpeg2000DecorrelationRows
{
    /// <summary>Widens 32-bit integer samples to doubles, reading each source element before its slot is overwritten.</summary>
    /// <param name="source">The integers, which may share memory with a later part of the destination.</param>
    /// <param name="destination">The double samples, starting at or before the source bytes.</param>
    internal static void WidenIntegers(ReadOnlySpan<int> source, Span<double> destination)
    {
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            for (; index <= source.Length - Vector128<int>.Count; index += Vector128<int>.Count)
            {
                var values = Vector128.LoadUnsafe(in source[index]);
                var lower = Vector128.ConvertToDouble(Vector128.WidenLower(values));
                var upper = Vector128.ConvertToDouble(Vector128.WidenUpper(values));
                Vector256.Create(lower, upper).StoreUnsafe(ref destination[index]);
            }
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= source.Length - Vector128<int>.Count; index += Vector128<int>.Count)
            {
                var values = Vector128.LoadUnsafe(in source[index]);
                var lower = Vector128.ConvertToDouble(Vector128.WidenLower(values));
                var upper = Vector128.ConvertToDouble(Vector128.WidenUpper(values));
                lower.StoreUnsafe(ref destination[index]);
                upper.StoreUnsafe(ref destination[index + Vector128<double>.Count]);
            }
        }

        for (; index < source.Length; index++)
        {
            destination[index] = source[index];
        }
    }

    /// <summary>Widens and scales single-precision samples, reading each source element before its slot is overwritten.</summary>
    /// <param name="source">The single-precision samples, which may share memory with a later part of the destination.</param>
    /// <param name="destination">The double samples, starting at or before the source bytes.</param>
    /// <param name="scale">The multiplier from normalized to native units.</param>
    internal static void WidenSingles(ReadOnlySpan<float> source, Span<double> destination, double scale)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var factor = Vector128.Create(scale);
            for (; index <= source.Length - Vector128<float>.Count; index += Vector128<float>.Count)
            {
                var values = Vector128.LoadUnsafe(in source[index]);
                var lower = Vector128.WidenLower(values) * factor;
                var upper = Vector128.WidenUpper(values) * factor;
                lower.StoreUnsafe(ref destination[index]);
                upper.StoreUnsafe(ref destination[index + Vector128<double>.Count]);
            }
        }

        for (; index < source.Length; index++)
        {
            destination[index] = source[index] * scale;
        }
    }

    /// <summary>Starts the accumulated row with the first weighted input, so the row needs no clearing.</summary>
    /// <param name="destination">The row accumulator.</param>
    /// <param name="input">The first input component row of the same length.</param>
    /// <param name="weight">The matrix coefficient.</param>
    internal static void Multiply(Span<double> destination, ReadOnlySpan<double> input, double weight)
    {
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var factor = Vector256.Create(weight);
            for (; index <= destination.Length - Vector256<double>.Count; index += Vector256<double>.Count)
            {
                (Vector256.LoadUnsafe(in input[index]) * factor).StoreUnsafe(ref destination[index]);
            }
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            var factor = Vector128.Create(weight);
            for (; index <= destination.Length - Vector128<double>.Count; index += Vector128<double>.Count)
            {
                (Vector128.LoadUnsafe(in input[index]) * factor).StoreUnsafe(ref destination[index]);
            }
        }

        for (; index < destination.Length; index++)
        {
            destination[index] = input[index] * weight;
        }
    }

    /// <summary>Adds the weighted input to the accumulated row.</summary>
    /// <param name="destination">The row accumulator.</param>
    /// <param name="input">One input component row of the same length.</param>
    /// <param name="weight">The matrix coefficient.</param>
    internal static void MultiplyAdd(Span<double> destination, ReadOnlySpan<double> input, double weight)
    {
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var factor = Vector256.Create(weight);
            for (; index <= destination.Length - Vector256<double>.Count; index += Vector256<double>.Count)
            {
                var sum = Vector256.LoadUnsafe(ref destination[index]) + (Vector256.LoadUnsafe(in input[index]) * factor);
                sum.StoreUnsafe(ref destination[index]);
            }
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            var factor = Vector128.Create(weight);
            for (; index <= destination.Length - Vector128<double>.Count; index += Vector128<double>.Count)
            {
                var sum = Vector128.LoadUnsafe(ref destination[index]) + (Vector128.LoadUnsafe(in input[index]) * factor);
                sum.StoreUnsafe(ref destination[index]);
            }
        }

        for (; index < destination.Length; index++)
        {
            destination[index] += input[index] * weight;
        }
    }

    /// <summary>Adds a constant to every sample in the row.</summary>
    /// <param name="destination">The row accumulator.</param>
    /// <param name="value">The value to add.</param>
    internal static void AddScalar(Span<double> destination, double value)
    {
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var addend = Vector256.Create(value);
            for (; index <= destination.Length - Vector256<double>.Count; index += Vector256<double>.Count)
            {
                (Vector256.LoadUnsafe(ref destination[index]) + addend).StoreUnsafe(ref destination[index]);
            }
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            var addend = Vector128.Create(value);
            for (; index <= destination.Length - Vector128<double>.Count; index += Vector128<double>.Count)
            {
                (Vector128.LoadUnsafe(ref destination[index]) + addend).StoreUnsafe(ref destination[index]);
            }
        }

        for (; index < destination.Length; index++)
        {
            destination[index] += value;
        }
    }

    /// <summary>Clips each sample to the CBD range and rounds it to the nearest integer, ties to even.</summary>
    /// <param name="row">The reconstructed row; reused for the integer codes.</param>
    /// <param name="low">The smallest representable sample.</param>
    /// <param name="high">The largest representable sample.</param>
    /// <returns>The integer codes, sharing the row's memory.</returns>
    /// <exception cref="InvalidDataException">A sample is not a number.</exception>
    internal static Span<long> RoundToCodes(Span<double> row, double low, double high)
    {
        var codes = MemoryMarshal.Cast<double, long>(row);
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var minimum = Vector256.Create(low);
            var maximum = Vector256.Create(high);
            for (; index <= row.Length - Vector256<double>.Count; index += Vector256<double>.Count)
            {
                var samples = Vector256.LoadUnsafe(ref row[index]);
                ThrowIfNaN(Vector256.IsNaN(samples) != Vector256<double>.Zero);
                Vector256.ConvertToInt64(Vector256.Round(Vector256.Clamp(samples, minimum, maximum))).StoreUnsafe(ref codes[index]);
            }
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            var minimum = Vector128.Create(low);
            var maximum = Vector128.Create(high);
            for (; index <= row.Length - Vector128<double>.Count; index += Vector128<double>.Count)
            {
                var samples = Vector128.LoadUnsafe(ref row[index]);
                ThrowIfNaN(Vector128.IsNaN(samples) != Vector128<double>.Zero);
                Vector128.ConvertToInt64(Vector128.Round(Vector128.Clamp(samples, minimum, maximum))).StoreUnsafe(ref codes[index]);
            }
        }

        for (; index < row.Length; index++)
        {
            var sample = row[index];
            ThrowIfNaN(double.IsNaN(sample));
            codes[index] = (long)Math.Round(Math.Clamp(sample, low, high));
        }

        return codes;
    }

    /// <summary>Rejects an indeterminate matrix result.</summary>
    /// <param name="nan">Whether any sample was not a number.</param>
    /// <exception cref="InvalidDataException">A sample is not a number.</exception>
    private static void ThrowIfNaN(bool nan)
    {
        if (nan)
        {
            throw new InvalidDataException("JPEG 2000 array decorrelation produced an indeterminate sample.");
        }
    }
}
