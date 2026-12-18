// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Containers.MpegProgram;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>
/// Plays an index of packets over several tracks: the H.264, MPEG-1 and MPEG-2 video and the AAC and MPEG audio (layers 1, 2 and 3)
/// sound of an MPEG transport stream's first program, or the streams of an MPEG program stream, which <see cref="MpegProgramContainer"/> indexes.
/// </summary>
internal sealed class MpegTsContainer : MediaContainer
{
    /// <summary>The stream, released when the container is disposed.</summary>
    private readonly Stream _source;

    /// <summary>The packets in file order, in a pooled array returned when the container is disposed.</summary>
    private readonly MpegTsPacket[] _packets;

    /// <summary>The packets in use at the start of <see cref="_packets"/>.</summary>
    private readonly int _count;

    /// <summary>For each track, where its elementary stream's bytes lie in the file.</summary>
    private readonly ContainerPooledList<MpegProgramVideoSegment>[] _segments;

    /// <summary>The tracks, which say whether a packet's bytes need turning to the order the decoders read.</summary>
    private readonly MediaTrack[] _tracks;

    /// <summary>The track whose key frames seeks land on: the first video track, or the first track when there is no video.</summary>
    private readonly int _seekTrack;

    /// <summary>The pooled buffer a packet's file range is read into, returned when the container is disposed.</summary>
    private byte[] _scratch = [];

    /// <summary>The index of the next packet to read.</summary>
    private int _next;

    /// <summary>One once the container has been disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="MpegTsContainer"/> class.</summary>
    /// <param name="source">The file, owned from now on.</param>
    /// <param name="index">The file's packets and tracks; the container owns the packet array from now on.</param>
    /// <exception cref="InvalidDataException">The timestamps give a length a <see cref="TimeSpan"/> cannot hold.</exception>
    internal MpegTsContainer(Stream source, in MpegTsFileIndex index)
    {
        _source = source;
        _packets = index.Packets;
        _count = index.Count;
        _segments = index.Segments;
        _tracks = index.Tracks;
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
        var output = packet.Begin(entry.Track, entry.Length, entry.Time, entry.Duration, entry.IsKey);
        if (!MpegTsSegments.CopyRange(_source, _segments[entry.Track].Items, entry.StreamOffset, output, ref _scratch))
        {
            packet.Clear();
            return false;
        }

        if (_tracks[entry.Track].Codec == MediaCodec.Pcm)
        {
            // MPEG systems store linear sound big-endian; the decoder reads it little-endian.
            MpegProgramLinearPcmTrack.SwapToLittleEndian(output);
        }

        _next++;
        return true;
    }

    /// <inheritdoc/>
    public override bool Seek(TimeSpan position)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var target = position.TotalSeconds;
        var index = -1;
        for (var candidate = 0; candidate < _count; candidate++)
        {
            var entry = _packets[candidate];
            if (entry.Track == _seekTrack && entry.IsKey && entry.Time <= target)
            {
                index = candidate;
            }
        }

        _next = Math.Max(index, 0);
        return true;
    }

    /// <summary>Tries to open an MPEG transport stream.</summary>
    /// <param name="source">The seekable file, positioned at its first byte.</param>
    /// <returns>The container, or null when the file is not a transport stream or holds no stream this library reads. The stream position is restored.</returns>
    internal static MpegTsContainer? TryOpen(Stream source)
    {
        if (!source.CanSeek)
        {
            return null;
        }

        var start = source.Position;
        var window = new FileWindow(source);
        try
        {
            return new(source, MpegTsIndexReader.Read(window, source, start, CancellationToken.None));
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
        ArrayPool<MpegTsPacket>.Shared.Return(_packets);
        MpegTsSegments.ReturnScratch(_scratch);
        foreach (var segments in _segments)
        {
            segments.Return();
        }
    }
}
