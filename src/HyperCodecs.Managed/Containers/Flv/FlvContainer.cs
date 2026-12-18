// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Containers.Flv;

/// <summary>Opens a Flash Video file: one optional video stream and one optional audio stream, indexed when the file opens.</summary>
internal sealed class FlvContainer : MediaContainer
{
    /// <summary>The milliseconds in a second.</summary>
    private const double MillisecondsPerSecond = 1_000;

    /// <summary>The stream, released when the container is disposed.</summary>
    private readonly Stream _source;

    /// <summary>The packets in file order, in a pooled array returned when the container is disposed.</summary>
    private readonly FlvPacket[] _packets;

    /// <summary>The packets in use at the start of <see cref="_packets"/>.</summary>
    private readonly int _count;

    /// <summary>Whether seeks land on video key frames; otherwise they land on sound packets.</summary>
    private readonly bool _seeksOnVideo;

    /// <summary>The track number of the video stream, or -1.</summary>
    private readonly int _videoTrack;

    /// <summary>The track number of the audio stream, or -1.</summary>
    private readonly int _audioTrack;

    /// <summary>The index of the next packet to read.</summary>
    private int _next;

    /// <summary>One once the container has been disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="FlvContainer"/> class.</summary>
    /// <param name="source">The file, owned from now on.</param>
    /// <param name="index">The file's packets and tracks; the container owns the packet array from now on.</param>
    /// <exception cref="InvalidDataException">The timestamps give a length a <see cref="TimeSpan"/> cannot hold.</exception>
    private FlvContainer(Stream source, in FlvIndex index)
    {
        _source = source;
        _packets = index.Packets;
        _count = index.Count;
        Tracks = index.Tracks;
        Duration = ContainerDuration.FromSeconds(index.Duration);
        _videoTrack = Array.FindIndex(index.Tracks, static track => track.Kind == MediaTrackKind.Video);
        _audioTrack = Array.FindIndex(index.Tracks, static track => track.Kind == MediaTrackKind.Audio);
        _seeksOnVideo = HasVideoKey(_packets.AsSpan(0, _count));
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
        var output = packet.Begin(
            entry.IsVideo ? _videoTrack : _audioTrack,
            entry.Length,
            Math.Max(0, entry.PresentationTime) / MillisecondsPerSecond,
            entry.Duration / MillisecondsPerSecond,
            entry.IsKey);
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
        var target = position.TotalMilliseconds;
        var first = 0;
        var end = _count;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (_packets[middle].DecodeTime <= target)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        // Step back from the last packet at or before the target to the packet decoding can start from.
        var index = first - 1;
        while (index > 0 && !IsSeekPoint(_packets[index]))
        {
            index--;
        }

        _next = Math.Max(index, 0);
        return true;
    }

    /// <summary>Tries to open an FLV file.</summary>
    /// <param name="source">The seekable file, positioned at its first byte.</param>
    /// <returns>The container, or null when the file is not FLV or holds no audio or video. The stream position is restored.</returns>
    internal static FlvContainer? TryOpen(Stream source)
    {
        var start = source.Position;
        var window = new FileWindow(source);
        try
        {
            return new(source, FlvIndexReader.Read(window, start, CancellationToken.None));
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
        ArrayPool<FlvPacket>.Shared.Return(_packets);
    }

    /// <summary>Checks whether any packet is a video key frame.</summary>
    /// <param name="packets">The packets in use.</param>
    /// <returns>Whether one is.</returns>
    private static bool HasVideoKey(ReadOnlySpan<FlvPacket> packets)
    {
        foreach (var packet in packets)
        {
            if (packet is { IsVideo: true, IsKey: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks whether decoding can start from a packet: a video key frame, or a sound packet when the file has no video key frame.</summary>
    /// <param name="packet">The packet.</param>
    /// <returns>Whether a seek can land on it.</returns>
    private bool IsSeekPoint(in FlvPacket packet) => packet.IsKey && packet.IsVideo == _seeksOnVideo;
}
