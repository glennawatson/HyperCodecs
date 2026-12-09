// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Opens a bare MPEG-1 or MPEG-2 elementary video stream as one seekable track.</summary>
internal sealed class MpegVideoElementaryContainer : MediaContainer
{
    /// <summary>The input stream, owned by the open container.</summary>
    private readonly Stream _stream;

    /// <summary>The indexed packet offsets, in decode order.</summary>
    private readonly List<MpegVideoFilePacket> _packets;

    /// <summary>Packet indices where a keyframe is preceded by a fresh sequence header.</summary>
    private readonly int[] _seekPoints;

    /// <summary>The index of the next packet to read.</summary>
    private int _next;

    /// <summary>Initializes a new instance of the <see cref="MpegVideoElementaryContainer"/> class.</summary>
    /// <param name="stream">The input stream.</param>
    /// <param name="index">The initialized track and packet index.</param>
    internal MpegVideoElementaryContainer(Stream stream, MpegVideoElementaryIndex index)
    {
        _stream = stream;
        _packets = index.Packets;
        Tracks = [index.Track];
        Duration = ContainerDuration.FromSeconds(index.Duration);
        _seekPoints = FindSeekPoints(index.Packets);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<MediaTrack> Tracks { get; }

    /// <inheritdoc/>
    public override TimeSpan Duration { get; }

    /// <inheritdoc/>
    public override bool ReadPacket(MediaPacket packet) => ReadPacket(packet, CancellationToken.None);

    /// <inheritdoc/>
    public override bool Seek(TimeSpan position)
    {
        // The index only exists for a stream whose first picture is a random-access picture after a sequence header, so there is always a seek point.
        var first = 0;
        var end = _seekPoints.Length;
        var target = position.TotalSeconds;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (_packets[_seekPoints[middle]].Time <= target)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        _next = _seekPoints[Math.Max(first - 1, 0)];
        return true;
    }

    /// <summary>Opens a stream that begins with an MPEG video sequence header.</summary>
    /// <param name="stream">The seekable input stream.</param>
    /// <returns>The container, or null with the stream left at its original position.</returns>
    internal static MpegVideoElementaryContainer? TryOpen(Stream stream)
    {
        if (!stream.CanSeek)
        {
            return null;
        }

        var originalPosition = stream.Position;
        var window = new FileWindow(stream);
        try
        {
            var offset = FindSequenceHeader(window, originalPosition);
            if (offset >= 0)
            {
                var index = MpegVideoElementaryIndexReader.Read(window, offset, CancellationToken.None);
                return new(stream, index);
            }
        }
        catch (InvalidDataException)
        {
            // A false probe must leave the stream usable by the next container reader.
        }
        finally
        {
            window.Release();
            stream.Position = originalPosition;
        }

        return null;
    }

    /// <summary>Checks the first nonzero byte for the sequence start code after optional zero padding.</summary>
    /// <param name="window">The buffered input.</param>
    /// <param name="first">The original file offset.</param>
    /// <returns>The sequence start offset, or minus one if a different format was found.</returns>
    internal static long FindSequenceHeader(FileWindow window, long first)
    {
        const int PrefixZeros = 2;
        const int PrefixRemainder = 2;
        var offset = first;
        while (offset < window.Length)
        {
            var data = window.Get(offset, 1);
            if (data.IsEmpty)
            {
                break;
            }

            var nonzeroByte = data.IndexOfAnyExcept((byte)0);
            if (nonzeroByte >= 0)
            {
                var position = offset + nonzeroByte;
                ReadOnlySpan<byte> marker = [1, MpegVideoStartCodes.Sequence];
                return position - first >= PrefixZeros && window.Get(position, PrefixRemainder).StartsWith(marker) ? position - PrefixZeros : -1;
            }

            offset += data.Length;
        }

        return -1;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _stream.Dispose();
        }
    }

    /// <summary>Indexes the packets that independently initialize the decoder.</summary>
    /// <param name="packets">The full picture index in decode order.</param>
    /// <returns>Exactly one entry per seekable packet.</returns>
    private static int[] FindSeekPoints(List<MpegVideoFilePacket> packets)
    {
        var count = 0;
        foreach (var packet in packets)
        {
            if (packet.IsKey && packet.HasSequenceHeader)
            {
                count++;
            }
        }

        var indices = new int[count];
        var next = 0;
        for (var index = 0; index < packets.Count; index++)
        {
            var packet = packets[index];
            if (!packet.IsKey || !packet.HasSequenceHeader)
            {
                continue;
            }

            indices[next] = index;
            next++;
        }

        return indices;
    }

    /// <summary>Reads the complete indexed packet and advances only if all its bytes are available.</summary>
    /// <param name="packet">Receives the coded data and presentation metadata.</param>
    /// <param name="cancellationToken">Cancels before reading the indexed packet.</param>
    /// <returns>Whether an entire packet remains.</returns>
    private bool ReadPacket(MediaPacket packet, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        cancellationToken.ThrowIfCancellationRequested();
        if (_next >= _packets.Count)
        {
            return false;
        }

        var indexed = _packets[_next];
        _stream.Position = indexed.Offset;
        var destination = packet.Begin(0, indexed.Length, indexed.Time, indexed.Duration, indexed.IsKey);
        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = _stream.Read(destination);
            if (read == 0)
            {
                packet.Clear();
                return false;
            }

            destination = destination[read..];
        }

        _next++;
        return true;
    }
}
