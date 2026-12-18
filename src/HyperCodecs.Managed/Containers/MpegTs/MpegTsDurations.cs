// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Gives video packets a duration, which a transport stream does not record.</summary>
internal static class MpegTsDurations
{
    /// <summary>Sets every packet's duration to the shortest gap between two presentation times, the frame period.</summary>
    /// <param name="packets">One track's packets, in decoding order.</param>
    internal static void Fill(Span<MpegTsPacket> packets)
    {
        var times = ArrayPool<double>.Shared.Rent(packets.Length);
        try
        {
            var sorted = times.AsSpan(0, packets.Length);
            for (var index = 0; index < packets.Length; index++)
            {
                sorted[index] = packets[index].Time;
            }

            sorted.Sort();
            var period = double.PositiveInfinity;
            for (var index = 1; index < sorted.Length; index++)
            {
                var gap = sorted[index] - sorted[index - 1];
                period = gap > 0 ? Math.Min(period, gap) : period;
            }

            period = double.IsPositiveInfinity(period) ? 0 : period;
            foreach (ref var packet in packets)
            {
                packet = packet with { Duration = period };
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(times);
        }
    }
}
