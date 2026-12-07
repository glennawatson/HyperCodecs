// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Represents the inverse registration of a single row or column in integer units.</summary>
/// <param name="Start">The output origin relative to the first sample, including the low-tie rounding bias.</param>
/// <param name="Advance">The numerator increment between two consecutive output positions, or zero for an inactive axis.</param>
/// <param name="Interval">The numerator distance between two consecutive input samples.</param>
[DebuggerDisplay("({Start} + x * {Advance}) / {Interval}")]
internal readonly record struct Jpeg2000RegistrationAxis(long Start, long Advance, long Interval)
{
    /// <summary>Gets whether to apply registration rather than the native SIZ sampling rule.</summary>
    internal bool Active => Advance != 0;

    /// <summary>Gets whether the mapped sequence is aligned to the first native sample.</summary>
    internal bool Aligned => Start >= 0 && Start < Advance;

    /// <summary>Gets the unclipped first index of a unit-rate axis.</summary>
    internal long UnitOrigin => DivideFloor(Start, Interval, out _);

    /// <summary>Finds the nearest sample, extending the first and last samples at the edges.</summary>
    /// <param name="position">The zero-based output coordinate.</param>
    /// <param name="count">The number of native samples.</param>
    /// <returns>The bounded native sample index.</returns>
    internal int GetIndex(int position, int count) => (int)Math.Clamp((Start + (position * Advance)) / Interval, 0, count - 1);

    /// <summary>Starts an exact sequential walk without dividing for each destination column.</summary>
    /// <returns>The cursor at the first position.</returns>
    internal Jpeg2000RegistrationAxisCursor Begin()
    {
        var index = DivideFloor(Start, Interval, out var phase);
        var step = Math.DivRem(Advance, Interval, out var delta);
        return new(index, phase, step, delta, Interval);
    }

    /// <summary>Uses a nonnegative phase even when the first sample falls after the output origin.</summary>
    /// <param name="value">The signed position relative to the first sample.</param>
    /// <param name="interval">The positive sample interval.</param>
    /// <param name="phase">The nonnegative remainder.</param>
    /// <returns>The index rounded down.</returns>
    private static long DivideFloor(long value, long interval, out long phase)
    {
        var quotient = Math.DivRem(value, interval, out phase);
        if (phase >= 0)
        {
            return quotient;
        }

        phase += interval;
        return quotient - 1;
    }
}
