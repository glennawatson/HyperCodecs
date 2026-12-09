// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Matroska;

/// <summary>Groups already coded video frames into finite, unlaced SimpleBlock Clusters.</summary>
internal static class MatroskaVideoClusters
{
    /// <summary>The recommended maximum difference between the first and last timestamps in a Cluster.</summary>
    private const long MaximumClusterMilliseconds = 5_000;

    /// <summary>The recommended maximum Cluster payload before a new packet would be added.</summary>
    private const ulong MaximumClusterBytes = 5_000_000;

    /// <summary>The one-byte track-number VINT for track 1.</summary>
    private const byte TrackOneVint = 0x81;

    /// <summary>The bit that marks an independently decodable frame in a SimpleBlock.</summary>
    private const byte KeyFrameFlag = 0x80;

    /// <summary>The SimpleBlock header length: one track-number byte, two timestamp bytes, and one flags byte.</summary>
    private const int BlockHeaderLength = sizeof(short) + sizeof(byte) + sizeof(byte);

    /// <summary>Gets the rounded number of 1 ms Segment ticks (RFC 9559, §11).</summary>
    /// <param name="timestamp">A nonnegative timestamp.</param>
    /// <returns>The time in whole milliseconds.</returns>
    internal static long Milliseconds(TimeSpan timestamp)
    {
        const long HalfMillisecond = TimeSpan.TicksPerMillisecond / 2;
        var milliseconds = Math.DivRem(timestamp.Ticks, TimeSpan.TicksPerMillisecond, out var remainder);
        return remainder >= HalfMillisecond ? milliseconds + 1 : milliseconds;
    }

    /// <summary>Measures the complete Cluster elements, without inspecting the coded packet contents.</summary>
    /// <param name="frames">The validated presentation-ordered packets.</param>
    /// <param name="cancellationToken">Cancels the size scan.</param>
    /// <returns>The total Cluster size including headers.</returns>
    internal static ulong Measure(ReadOnlySpan<MatroskaVideoFrame> frames, CancellationToken cancellationToken)
    {
        ulong bytes = 0;
        while (!frames.IsEmpty)
        {
            var cluster = FindCluster(frames, cancellationToken);
            bytes += EbmlOutput.ElementLength(MatroskaIdentifiers.Cluster, cluster.PayloadLength);
            frames = frames[cluster.FrameCount..];
        }

        return bytes;
    }

    /// <summary>Appends all Clusters with exact sizes to a forward-only output.</summary>
    /// <param name="destination">The output for the serialized Clusters.</param>
    /// <param name="frames">The validated presentation-ordered packets.</param>
    /// <param name="cancellationToken">Cancels before packet headers and between payload chunks.</param>
    internal static void Write(IBufferWriter<byte> destination, ReadOnlySpan<MatroskaVideoFrame> frames, CancellationToken cancellationToken)
    {
        while (!frames.IsEmpty)
        {
            var cluster = FindCluster(frames, cancellationToken);
            EbmlOutput.WriteHeader(destination, MatroskaIdentifiers.Cluster, cluster.PayloadLength);
            EbmlOutput.WriteUnsigned(destination, MatroskaIdentifiers.ClusterTimestamp, (ulong)cluster.Timestamp);
            foreach (ref readonly var frame in frames[..cluster.FrameCount])
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteBlock(destination, in frame, (short)(Milliseconds(frame.Timestamp) - cluster.Timestamp), cancellationToken);
            }

            frames = frames[cluster.FrameCount..];
        }
    }

    /// <summary>Finds the next Cluster boundary by time and byte size (RFC 9559, §25.1).</summary>
    /// <param name="frames">The remaining sorted frames, with at least one frame.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The count, size and base timestamp of the next Cluster.</returns>
    private static WritingCluster FindCluster(ReadOnlySpan<MatroskaVideoFrame> frames, CancellationToken cancellationToken)
    {
        var timestamp = Milliseconds(frames[0].Timestamp);

        // Include one packet even if it alone exceeds the recommended byte limit.
        var length = EbmlOutput.UnsignedLength(MatroskaIdentifiers.ClusterTimestamp, (ulong)timestamp) + BlockLength(frames[0].Data.Length);
        var count = 1;
        while (count < frames.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ref readonly var next = ref frames[count];
            var nextLength = BlockLength(next.Data.Length);
            if (length + nextLength > MaximumClusterBytes || Milliseconds(next.Timestamp) - timestamp > MaximumClusterMilliseconds)
            {
                break;
            }

            length += nextLength;
            count++;
        }

        return new(count, length, timestamp);
    }

    /// <summary>Measures one packet as an entire SimpleBlock element.</summary>
    /// <param name="packetLength">The coded payload length.</param>
    /// <returns>The on-wire block length in bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong BlockLength(int packetLength) => EbmlOutput.ElementLength(MatroskaIdentifiers.SimpleBlock, (ulong)packetLength + BlockHeaderLength);

    /// <summary>Appends an unlaced SimpleBlock (RFC 9559, §§10.2 and 10.3).</summary>
    /// <param name="destination">The output for the block header and payload.</param>
    /// <param name="frame">The source packet and random-access flag.</param>
    /// <param name="offset">The frame time relative to the Cluster in milliseconds.</param>
    /// <param name="cancellationToken">Cancels while copying the coded data.</param>
    private static void WriteBlock(IBufferWriter<byte> destination, in MatroskaVideoFrame frame, short offset, CancellationToken cancellationToken)
    {
        var size = (ulong)frame.Data.Length + BlockHeaderLength;
        var elementHeaderLength = EbmlOutput.HeaderLength(MatroskaIdentifiers.SimpleBlock, size);
        var headerLength = elementHeaderLength + BlockHeaderLength;
        var header = destination.GetSpan(headerLength);
        EbmlOutput.WriteHeader(header, MatroskaIdentifiers.SimpleBlock, size);
        var block = header.Slice(elementHeaderLength, BlockHeaderLength);
        block[0] = TrackOneVint;
        BinaryPrimitives.WriteInt16BigEndian(block[1..], offset);
        block[^1] = frame.IsKeyFrame ? KeyFrameFlag : (byte)0;
        destination.Advance(headerLength);
        EbmlOutput.WritePayload(destination, frame.Data.Span, cancellationToken);
    }

    /// <summary>Measures the next Cluster and identifies which packets it contains.</summary>
    /// <param name="FrameCount">The number of frames in the Cluster.</param>
    /// <param name="PayloadLength">The byte count of the Cluster's complete payload.</param>
    /// <param name="Timestamp">The millisecond timestamp of its first frame.</param>
    private readonly record struct WritingCluster(int FrameCount, ulong PayloadLength, long Timestamp);
}
