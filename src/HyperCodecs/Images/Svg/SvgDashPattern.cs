// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>Locates intervals in one periodic SVG dash pattern under SVG 2 §§13.5.6 and 13.5.7.</summary>
/// <param name="intervals">The painted intervals within one cycle.</param>
/// <param name="period">The length of the cycle, including its gaps.</param>
/// <param name="offset">The initial distance through the cycle.</param>
internal readonly ref struct SvgDashPattern(ReadOnlySpan<SvgDashPatternInterval> intervals, double period, double offset)
{
    /// <summary>The painted intervals within one cycle.</summary>
    private readonly ReadOnlySpan<SvgDashPatternInterval> _intervals = intervals;

    /// <summary>The limiting dash geometry at a subpath origin under infinite length calibration.</summary>
    internal enum InitialDash
    {
        /// <summary>The origin falls within an infinite gap.</summary>
        None = 0,

        /// <summary>The origin lies on a dash boundary without a painted interval after it.</summary>
        Point = 1,

        /// <summary>The origin is followed by an infinite dash.</summary>
        Solid = 2,
    }

    /// <summary>Gets whether the dash and gap lengths sum to zero.</summary>
    internal bool IsSolid => period == 0;

    /// <summary>Gets the state of the pattern at the start of each subpath.</summary>
    internal double InitialPhase => Advance(0, offset);

    /// <summary>Resolves one complete cycle into the caller's storage.</summary>
    /// <param name="array">The inherited or declared dash and gap lengths.</param>
    /// <param name="offset">The start offset of each subpath.</param>
    /// <param name="intervals">Storage for one cycle of painted intervals.</param>
    /// <param name="diagonal">The current normalized viewport diagonal.</param>
    /// <param name="scale">The ratio between the geometric and author-specified path lengths.</param>
    /// <param name="cancellationToken">Cancels processing a long dash array.</param>
    /// <returns>The interval search data.</returns>
    internal static SvgDashPattern Create(SvgDashArray array, SvgDashLength offset, Span<SvgDashPatternInterval> intervals, float diagonal, double scale, CancellationToken cancellationToken)
    {
        var source = array.Source.Span;
        var tokens = source;
        var distance = 0D;
        for (var i = 0; i < intervals.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = distance + Next(source, ref tokens).Resolve(diagonal, scale);
            intervals[i] = new(distance, end);
            distance = end + Next(source, ref tokens).Resolve(diagonal, scale);
        }

        return new(intervals, distance, offset.Resolve(diagonal, scale));
    }

    /// <summary>Gets the dash at the initial phase when no finite path distance can advance that phase.</summary>
    /// <returns>Whether the initial phase paints nothing, a point, or the whole subpath.</returns>
    internal InitialDash AtInfiniteScale()
    {
        var phase = InitialPhase;
        var following = Relative(FindAfter(phase), phase);
        if (following.Start <= 0)
        {
            return InitialDash.Solid;
        }

        return Relative(Find(phase), phase).Start <= 0 ? InitialDash.Point : InitialDash.None;
    }

    /// <summary>Advances a phase without accumulating distances through the whole document.</summary>
    /// <param name="phase">A position within the current cycle.</param>
    /// <param name="distance">The signed distance to advance.</param>
    /// <returns>The resulting position in the next or current cycle.</returns>
    internal double Advance(double phase, double distance)
    {
        var next = phase + (distance % period);
        if (next >= period)
        {
            return next - period;
        }

        return next < 0 ? next + period : next;
    }

    /// <summary>Tests whether the parts adjacent to a closed subpath's seam are both painted.</summary>
    /// <param name="start">The phase at the beginning of the contour.</param>
    /// <param name="end">The phase at the end of the contour.</param>
    /// <returns>Whether the stroke crosses the seam.</returns>
    internal bool ContinuesAtSeam(double start, double end)
    {
        var first = Relative(Find(start, includeEnd: false), start);
        var index = Find(end);
        var last = Relative(index, end);
        if (last.Start >= 0)
        {
            last = Relative(index - 1, end);
        }

        return first.Start <= 0 && first.End > 0 && last.Start < 0 && last.End >= 0;
    }

    /// <summary>Finds the first interval whose end is at or past the given phase.</summary>
    /// <param name="phase">The phase from zero up to the period.</param>
    /// <returns>The next interval index, including the index just past the last one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Find(double phase) => Find(phase, includeEnd: true);

    /// <summary>Finds the first interval extending strictly beyond the phase.</summary>
    /// <param name="phase">The distance into the current cycle.</param>
    /// <returns>The index of the first matching interval or the start of the next cycle.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int FindAfter(double phase) => Find(phase, includeEnd: false);

    /// <summary>Finds the last painted interval starting strictly before the end of an open subpath.</summary>
    /// <param name="phase">The phase reached at the end of the subpath.</param>
    /// <returns>The preceding interval index, possibly in the previous cycle.</returns>
    internal int FindBefore(double phase)
    {
        var previousCycle = phase == 0;
        var stop = previousCycle ? period : phase;
        var low = 0;
        var high = _intervals.Length;
        while (low < high)
        {
            var midpoint = low + ((high - low) >> 1);
            if (_intervals[midpoint].Start < stop)
            {
                low = midpoint + 1;
            }
            else
            {
                high = midpoint;
            }
        }

        return low - 1 - (previousCycle ? _intervals.Length : 0);
    }

    /// <summary>Gets one of the nearby intervals, across the cycle boundary if needed.</summary>
    /// <param name="index">The nearby interval's possibly wrapped index.</param>
    /// <param name="phase">The phase at the origin of the query.</param>
    /// <returns>The painted interval in coordinates relative to the phase.</returns>
    internal SvgDashPatternInterval Relative(int index, double phase)
    {
        if (index < 0)
        {
            phase += period;
            index += _intervals.Length;
        }
        else if (index >= _intervals.Length)
        {
            phase -= period;
            index -= _intervals.Length;
        }

        if (index >= _intervals.Length)
        {
            // Looking one past the next interval can cross two boundaries when the period has only one dash.
            phase -= period;
            index -= _intervals.Length;
        }

        var interval = _intervals[index];
        return new(interval.Start - phase, interval.End - phase);
    }

    /// <summary>Reads the next token from a validated array, repeating an odd-length list as needed.</summary>
    /// <param name="whole">The validated list.</param>
    /// <param name="tokens">The unconsumed part of the list.</param>
    /// <returns>The next specified length.</returns>
    private static SvgDashLength Next(ReadOnlySpan<char> whole, ref ReadOnlySpan<char> tokens)
    {
        if (tokens.IsEmpty)
        {
            tokens = whole;
        }

        _ = SvgDashArray.TryTake(ref tokens, out var token);
        _ = SvgDashLength.TryRead(token, out var length);
        return length;
    }

    /// <summary>Finds the interval indexed by its end, optionally excluding an exact match.</summary>
    /// <param name="phase">The distance into the current cycle.</param>
    /// <param name="includeEnd">Whether an interval ending at the phase counts.</param>
    /// <returns>The index of the first matching interval or the start of the next cycle.</returns>
    private int Find(double phase, bool includeEnd)
    {
        var low = 0;
        var high = _intervals.Length;
        while (low < high)
        {
            var midpoint = low + ((high - low) >> 1);
            var end = _intervals[midpoint].End;
            if (includeEnd ? end < phase : end <= phase)
            {
                low = midpoint + 1;
            }
            else
            {
                high = midpoint;
            }
        }

        return low;
    }
}
