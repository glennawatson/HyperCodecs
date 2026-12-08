// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Avi;

/// <summary>Matches index entries, which list each stream's chunks in order, to the packets found by scanning the data.</summary>
internal readonly ref struct AviKeyFrameMarker
{
    /// <summary>The exposed streams by stream number.</summary>
    private readonly ReadOnlySpan<AviStream> _streams;

    /// <summary>The packets in file order.</summary>
    private readonly Span<AviPacket> _packets;

    /// <summary>For each track, the index entries seen.</summary>
    private readonly Span<int> _ordinals;

    /// <summary>For each track, the packet the next entry is matched from.</summary>
    private readonly Span<int> _cursors;

    /// <summary>For each track, whether any index entry named it.</summary>
    private readonly Span<bool> _indexed;

    /// <summary>Initializes a new instance of the <see cref="AviKeyFrameMarker"/> struct.</summary>
    /// <param name="streams">The exposed streams by stream number.</param>
    /// <param name="packets">The packets in file order.</param>
    /// <param name="counts">Zeroed work space of twice the most streams: the entry counts, then the cursors, of each track.</param>
    /// <param name="indexed">Cleared flags, one for each of the most streams.</param>
    internal AviKeyFrameMarker(ReadOnlySpan<AviStream> streams, Span<AviPacket> packets, Span<int> counts, Span<bool> indexed)
    {
        _streams = streams;
        _packets = packets;
        _ordinals = counts[..AviHeaderReader.MostStreams];
        _cursors = counts.Slice(AviHeaderReader.MostStreams, AviHeaderReader.MostStreams);
        _indexed = indexed;
    }

    /// <summary>Takes the next index entry of a stream.</summary>
    /// <param name="number">The stream number the entry names.</param>
    /// <param name="isKey">Whether the entry marks a key frame.</param>
    internal void Take(int number, bool isKey)
    {
        if ((uint)number >= (uint)_streams.Length || _streams[number].Track is not { } track)
        {
            return;
        }

        var index = track.Index;
        var ordinal = _ordinals[index];
        _ordinals[index] = ordinal + 1;
        _indexed[index] = true;
        var cursor = _cursors[index];
        while (cursor < _packets.Length && (_packets[cursor].Track != index || _packets[cursor].Ordinal < ordinal))
        {
            cursor++;
        }

        _cursors[index] = cursor;

        // An entry for an empty chunk has no packet; the cursor then rests on the stream's next packet, which a later entry names.
        if (isKey && cursor < _packets.Length && _packets[cursor].Ordinal == ordinal)
        {
            _packets[cursor] = _packets[cursor] with { IsKey = true };
        }
    }

    /// <summary>Marks every sound packet, and every packet of a stream no index entry named, as a key frame.</summary>
    internal void Finish()
    {
        foreach (var stream in _streams)
        {
            if (stream.Track is { Kind: MediaTrackKind.Audio } track)
            {
                _indexed[track.Index] = false;
            }
        }

        foreach (ref var packet in _packets)
        {
            if (!_indexed[packet.Track])
            {
                packet = packet with { IsKey = true };
            }
        }
    }
}
