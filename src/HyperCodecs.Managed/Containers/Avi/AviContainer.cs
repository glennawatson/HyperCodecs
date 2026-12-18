// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Containers.Avi;

/// <summary>Opens an AVI file: its video and sound streams, indexed when the file opens.</summary>
internal sealed class AviContainer : MediaContainer
{
    /// <summary>The stream, released when the container is disposed.</summary>
    private readonly Stream _source;

    /// <summary>The packets in file order, in a pooled array returned when the container is disposed.</summary>
    private readonly AviPacket[] _packets;

    /// <summary>The packets in use at the start of <see cref="_packets"/>.</summary>
    private readonly int _count;

    /// <summary>The track whose key frames seeks land on: the first video track, or the first track when there is no video.</summary>
    private readonly int _seekTrack;

    /// <summary>The index of the next packet to read.</summary>
    private int _next;

    /// <summary>One once the container has been disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="AviContainer"/> class.</summary>
    /// <param name="source">The file, owned from now on.</param>
    /// <param name="index">The file's packets and tracks; the container owns the packet array from now on.</param>
    /// <exception cref="InvalidDataException">The timestamps give a length a <see cref="TimeSpan"/> cannot hold.</exception>
    private AviContainer(Stream source, in AviFileIndex index)
    {
        _source = source;
        _packets = index.Packets;
        _count = index.Count;
        Tracks = index.Tracks;
        Duration = ContainerDuration.FromSeconds(index.Duration);
        _seekTrack = Math.Max(Array.FindIndex(index.Tracks, static track => track.Kind == MediaTrackKind.Video), 0);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<MediaTrack> Tracks { get; }

    /// <inheritdoc/>
    public override TimeSpan Duration { get; }

    /// <inheritdoc/>
    public override bool ReadPacket(MediaPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_next >= _count)
        {
            return false;
        }

        var entry = _packets[_next];
        _source.Position = entry.Offset;
        var output = packet.Begin(entry.Track, entry.Length, entry.Time, entry.Duration, entry.IsKey);
        if (_source.ReadAtLeast(output, output.Length, false) != output.Length)
        {
            packet.Clear();
            return false;
        }

        _next++;
        return true;
    }

    /// <inheritdoc/>
    public override bool Seek(TimeSpan position)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var target = position.TotalSeconds;
        var first = 0;
        var end = _count;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (_packets[middle].Time <= target)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        // Step back from the last packet at or before the target to the key frame of the seek track that decoding can start from.
        var index = first - 1;
        while (index > 0 && !IsSeekPoint(_packets[index]))
        {
            index--;
        }

        _next = Math.Max(index, 0);
        return true;
    }

    /// <summary>Tries to open an AVI file.</summary>
    /// <param name="source">The seekable file, positioned at its first byte.</param>
    /// <returns>The container, or null when the file is not AVI or holds no stream this library reads. The stream position is restored.</returns>
    internal static AviContainer? TryOpen(Stream source)
    {
        if (!source.CanSeek)
        {
            return null;
        }

        var start = source.Position;
        var window = new FileWindow(source);
        try
        {
            return new(source, AviIndexReader.Read(window, start, CancellationToken.None));
        }
        catch (InvalidDataException)
        {
            return null;
        }
        finally
        {
            window.Release();
            source.Position = start;
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // The container has no finalizer, so only Dispose() calls this. The packet array goes back to the shared pool, so a second
        // dispose must not return it again.
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _source.Dispose();
        ArrayPool<AviPacket>.Shared.Return(_packets);
    }

    /// <summary>Checks whether decoding can start from a packet: a key frame of the seek track.</summary>
    /// <param name="packet">The packet.</param>
    /// <returns>Whether a seek can land on it.</returns>
    private bool IsSeekPoint(in AviPacket packet) => packet.IsKey && packet.Track == _seekTrack;
}
