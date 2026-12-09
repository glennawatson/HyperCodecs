// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Cuts the packetized elementary stream packets of an H.264 stream into access units, which a program stream does not align them to.</summary>
internal static class MpegProgramAccessUnits
{
    /// <summary>Replaces a stream's packetized elementary stream packet starts with the starts of its access units, and times the units that no packetized elementary stream packet timed.</summary>
    /// <param name="data">The stream, its starts replaced.</param>
    /// <param name="elementary">The stream's joined payloads.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    internal static void Split(MpegTsStreamData data, FileWindow elementary, CancellationToken cancellationToken)
    {
        var starts = new ContainerPooledList<MpegTsUnit>();
        try
        {
            Find(data, elementary, starts, cancellationToken);
            data.Units.Return();
            AddTimed(starts.Items, data.Units);
        }
        finally
        {
            starts.Return();
        }
    }

    /// <summary>Finds the start of every access unit.</summary>
    /// <param name="data">The stream.</param>
    /// <param name="elementary">The stream's joined payloads.</param>
    /// <param name="starts">Receives the starts, the first of each packetized elementary stream packet timed.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    private static void Find(MpegTsStreamData data, FileWindow elementary, ContainerPooledList<MpegTsUnit> starts, CancellationToken cancellationToken)
    {
        var scan = new MpegProgramAccessUnitScan(data.Segments, starts);
        var position = 0L;
        while (position < data.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = elementary.Get(position, MpegProgramAccessUnitScan.ChunkMinimum);
            var isLast = position + chunk.Length >= data.Length;
            var next = scan.Scan(chunk, position, isLast);
            position = isLast ? data.Length : next;
        }
    }

    /// <summary>Adds the starts as units, giving those without a time one counted from the times around them.</summary>
    /// <param name="starts">The starts in order.</param>
    /// <param name="units">Receives the units.</param>
    private static void AddTimed(ReadOnlySpan<MpegTsUnit> starts, ContainerPooledList<MpegTsUnit> units)
    {
        var first = NextTimed(starts, 0);
        if (first < 0)
        {
            foreach (var start in starts)
            {
                units.Add(start);
            }

            return;
        }

        // The pictures come at an even pace, so the pace between two timed units gives the times between them, and the first
        // pace gives the times of any before the first.
        var step = StepAfter(starts, first);
        var firstTime = starts[first].PresentationTimestamp.GetValueOrDefault();
        for (var index = 0; index < first; index++)
        {
            units.Add(starts[index] with { PresentationTimestamp = Wrap(firstTime - (step * (first - index))) });
        }

        var current = first;
        while (current < starts.Length)
        {
            var next = NextTimed(starts, current + 1);
            var end = next < 0 ? starts.Length : next;
            var currentTime = starts[current].PresentationTimestamp.GetValueOrDefault();
            step = next < 0 ? step : StepBetween(starts, current, next);
            units.Add(starts[current]);
            for (var between = current + 1; between < end; between++)
            {
                units.Add(starts[between] with { PresentationTimestamp = Wrap(currentTime + (step * (between - current))) });
            }

            current = end;
        }
    }

    /// <summary>Finds the next unit that has a time.</summary>
    /// <param name="starts">The starts.</param>
    /// <param name="from">The index to look from.</param>
    /// <returns>The index, or -1 when no unit from there on has a time.</returns>
    private static int NextTimed(ReadOnlySpan<MpegTsUnit> starts, int from)
    {
        for (var index = from; index < starts.Length; index++)
        {
            if (starts[index].PresentationTimestamp is not null)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Gets the ticks a unit takes between a timed unit and the next one that has a time.</summary>
    /// <param name="starts">The starts.</param>
    /// <param name="timed">The index of the timed unit.</param>
    /// <returns>The ticks for each unit, or 0 when no unit after it has a time.</returns>
    private static long StepAfter(ReadOnlySpan<MpegTsUnit> starts, int timed)
    {
        var next = NextTimed(starts, timed + 1);
        return next < 0 ? 0 : StepBetween(starts, timed, next);
    }

    /// <summary>Gets the ticks each unit takes between two timed units, across a wrap of the 33-bit clock.</summary>
    /// <param name="starts">The starts.</param>
    /// <param name="timed">The index of the earlier unit.</param>
    /// <param name="next">The index of the later unit.</param>
    /// <returns>The ticks for each unit.</returns>
    private static long StepBetween(ReadOnlySpan<MpegTsUnit> starts, int timed, int next)
    {
        var from = starts[timed].PresentationTimestamp.GetValueOrDefault();
        var to = starts[next].PresentationTimestamp.GetValueOrDefault();
        return (MpegProgramVideoClock.Unwrap(to, from) - from) / (next - timed);
    }

    /// <summary>Brings a clock reading back into the 33-bit range.</summary>
    /// <param name="ticks">The reading, which may be negative or past the range.</param>
    /// <returns>The reading modulo the clock's period.</returns>
    private static long Wrap(long ticks) => ticks & (MpegPacketizedElementaryStreamPayloadHeaders.ClockPeriod - 1);
}
