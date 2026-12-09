// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>A frame delay in seconds, encoded by two unsigned 16-bit values in PNG Third Edition §11.3.6.2.</summary>
/// <param name="Numerator">The numerator of the delay.</param>
/// <param name="Denominator">The positive denominator of the delay.</param>
internal readonly record struct PngFrameDelay(ushort Numerator, ushort Denominator)
{
    /// <summary>The longest frame duration representable by fcTL, in ticks.</summary>
    internal const long MaximumTicks = ushort.MaxValue * TimeSpan.TicksPerSecond;

    /// <summary>Encodes a validated delay exactly when it fits, otherwise rounding within fcTL's field widths.</summary>
    /// <param name="ticks">The validated delay in ticks, at most 65,535 seconds.</param>
    /// <returns>A legal delay fraction; a positive input never becomes a zero delay.</returns>
    internal static PngFrameDelay FromTicks(long ticks)
    {
        if (ticks == 0)
        {
            return new(0, 1);
        }

        var divisor = GreatestCommonDivisor(ticks, TimeSpan.TicksPerSecond);
        var numerator = ticks / divisor;
        var denominator = TimeSpan.TicksPerSecond / divisor;
        if (numerator <= ushort.MaxValue && denominator <= ushort.MaxValue)
        {
            return new((ushort)numerator, (ushort)denominator);
        }

        denominator = Math.Min(ushort.MaxValue, MaximumTicks / ticks);
        numerator = Math.Max(1, ((ticks * denominator) + (TimeSpan.TicksPerSecond >> 1)) / TimeSpan.TicksPerSecond);
        return new((ushort)numerator, (ushort)denominator);
    }

    /// <summary>Finds the common divisor that puts a positive delay in lowest terms.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns>The greatest common divisor.</returns>
    private static long GreatestCommonDivisor(long left, long right)
    {
        while (right != 0)
        {
            var remainder = left % right;
            left = right;
            right = remainder;
        }

        return left;
    }
}
