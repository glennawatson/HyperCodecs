// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Containers.Asf;

/// <summary>Opens an ASF file (.asf, .wmv, .wma): its sound and picture streams, indexed when the file opens.</summary>
internal sealed class AsfContainer : MediaContainer
{
    /// <summary>The stream, released when the container is disposed.</summary>
    private readonly Stream _source;

    /// <summary>The media objects in file order, in a pooled array returned when the container is disposed.</summary>
    private readonly AsfObject[] _objects;

    /// <summary>The objects in use at the start of <see cref="_objects"/>.</summary>
    private readonly int _count;

    /// <summary>The fragments the objects are made of, in a pooled array returned when the container is disposed.</summary>
    private readonly AsfFragment[] _fragments;

    /// <summary>The track whose key frames seeks land on.</summary>
    private readonly int _seekTrack;

    /// <summary>The index of key frame packets, or <see langword="null"/> when the file has none this reader can use.</summary>
    private readonly AsfSeekIndex? _seekIndex;

    /// <summary>The index of the next object to read.</summary>
    private int _next;

    /// <summary>One once the container has been disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="AsfContainer"/> class.</summary>
    /// <param name="source">The file, owned from now on.</param>
    /// <param name="index">The file's objects and tracks; the container owns the pooled arrays from now on.</param>
    /// <exception cref="InvalidDataException">The timestamps give a length a <see cref="TimeSpan"/> cannot hold.</exception>
    private AsfContainer(Stream source, in AsfFileIndex index)
    {
        _source = source;
        _objects = index.Scan.Objects;
        _count = index.Scan.ObjectCount;
        _fragments = index.Scan.Fragments;
        _seekTrack = index.SeekTrack;
        _seekIndex = index.Seek;
        Tracks = index.Tracks;
        Duration = ContainerDuration.FromSeconds(index.Duration);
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

        var entry = _objects[_next];
        if (!ReadFragments(entry, packet.Begin(entry.Track, entry.Length, entry.Time, entry.Duration, entry.IsKey)))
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
        var seconds = position.TotalSeconds;
        _next = _seekIndex is { } index ? SeekByIndex(index, seconds) : SeekByTime(seconds);
        return true;
    }

    /// <summary>Tries to open an ASF file.</summary>
    /// <param name="source">The seekable file, positioned at its first byte.</param>
    /// <returns>The container, or null when the file is not ASF or holds no stream this library reads. The stream position is restored.</returns>
    internal static AsfContainer? TryOpen(Stream source)
    {
        if (!source.CanSeek)
        {
            return null;
        }

        var start = source.Position;
        var window = new FileWindow(source);
        try
        {
            return new(source, AsfFileReader.Read(window, start, CancellationToken.None));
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
        // The container has no finalizer, so only Dispose() calls this. The arrays go back to the shared pool, so a second dispose
        // must not return them again.
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _source.Dispose();
        ArrayPool<AsfObject>.Shared.Return(_objects);
        ArrayPool<AsfFragment>.Shared.Return(_fragments);
        _seekIndex?.Offsets.Return();
    }

    /// <summary>Reads the fragments of an object from the file into the object's bytes.</summary>
    /// <param name="entry">The object.</param>
    /// <param name="output">The object's bytes, as long as the object.</param>
    /// <returns>Whether every fragment could be read.</returns>
    private bool ReadFragments(in AsfObject entry, Span<byte> output)
    {
        for (var at = entry.FirstFragment; at >= 0; at = _fragments[at].Next)
        {
            var fragment = _fragments[at];
            _source.Position = fragment.Offset;
            var target = output.Slice(fragment.ObjectOffset, fragment.Length);
            if (_source.ReadAtLeast(target, target.Length, false) != target.Length)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds the first object whose packet starts at or after a file offset.</summary>
    /// <param name="packetOffset">The file offset of a data packet.</param>
    /// <returns>The object's index, or the object count when none starts that late.</returns>
    private int FirstObjectAtOrAfter(long packetOffset)
    {
        var first = 0;
        var end = _count;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (_objects[middle].PacketOffset < packetOffset)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        return first;
    }

    /// <summary>Finds the key frame of the seek track at or before a time, starting from the packet the file's index names.</summary>
    /// <param name="index">The index.</param>
    /// <param name="seconds">The time in seconds.</param>
    /// <returns>The index of the object to start reading at.</returns>
    private int SeekByIndex(in AsfSeekIndex index, double seconds)
    {
        // Indexes are coarse and some writers' are loose, so the key frame is looked for forward from the indexed packet. An index
        // that names a packet after the time cannot be trusted.
        var start = FirstObjectAtOrAfter(index.OffsetAt(seconds));
        if (start >= _count || _objects[start].Time > seconds)
        {
            return SeekByTime(seconds);
        }

        var best = start;
        for (var at = start; at < _count && _objects[at].Time <= seconds; at++)
        {
            best = IsSeekPoint(_objects[at]) ? at : best;
        }

        return best;
    }

    /// <summary>Finds the key frame of the seek track at or before a time, for a file with no index.</summary>
    /// <param name="seconds">The time in seconds.</param>
    /// <returns>The index of the object to start reading at.</returns>
    private int SeekByTime(double seconds)
    {
        var first = 0;
        var end = _count;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (_objects[middle].Time <= seconds)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        // Step back from the last object at or before the time to the key frame of the seek track that decoding can start from.
        var index = first - 1;
        while (index > 0 && !IsSeekPoint(_objects[index]))
        {
            index--;
        }

        return Math.Max(index, 0);
    }

    /// <summary>Checks whether decoding can start from an object: a key frame of the seek track.</summary>
    /// <param name="entry">The object.</param>
    /// <returns>Whether a seek can land on it.</returns>
    private bool IsSeekPoint(in AsfObject entry) => entry.IsKey && entry.Track == _seekTrack;
}
