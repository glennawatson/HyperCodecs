// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Assigns presentation times while keeping packets stored in their decode order.</summary>
internal sealed class MpegVideoFileTimeline
{
    /// <summary>The wrapping range of temporal_reference.</summary>
    private const int ReferenceRange = MpegVideoEncodeHeaders.TemporalCount;

    /// <summary>How far a temporal reference can be unwrapped from the latest reference.</summary>
    private const int ReferenceHalfRange = ReferenceRange / 2;

    /// <summary>Pending presentation order entries from the current group.</summary>
    private readonly List<MpegVideoFilePresentationEntry> _presentation = [];

    /// <summary>The greatest unwrapped temporal reference of this group.</summary>
    private int _latestOrder;

    /// <summary>Gets the accumulated duration of the completed groups.</summary>
    internal double EndTime { get; private set; }

    /// <summary>Registers the temporal reference of a packet at its decode-order index.</summary>
    /// <param name="temporalReference">The ten-bit value from the coded picture header.</param>
    /// <param name="packetIndex">The index into the file's packet list.</param>
    internal void Record(int temporalReference, int packetIndex)
    {
        var order = (_latestOrder & ~(ReferenceRange - 1)) + temporalReference;
        var difference = order - _latestOrder;
        if (difference >= ReferenceHalfRange)
        {
            order -= ReferenceRange;
        }
        else if (difference < -ReferenceHalfRange)
        {
            order += ReferenceRange;
        }

        _latestOrder = Math.Max(_latestOrder, order);
        _presentation.Add(new(order, packetIndex));
    }

    /// <summary>Completes a group and assigns times in display order.</summary>
    /// <param name="packets">The index in decode order.</param>
    /// <param name="cancellationToken">Cancels while assigning times.</param>
    internal void AssignTimes(List<MpegVideoFilePacket> packets, CancellationToken cancellationToken)
    {
        _presentation.Sort(static (left, right) => left.Order.CompareTo(right.Order));
        foreach (var entry in _presentation)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var picture = packets[entry.PacketIndex];
            packets[entry.PacketIndex] = picture with { Time = EndTime };
            EndTime += picture.Duration;
        }

        _presentation.Clear();
        _latestOrder = 0;
    }
}
