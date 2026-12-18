// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Avi;

/// <summary>Counts each stream's chunks and units while an AVI file's data is scanned, to time each chunk.</summary>
internal ref struct AviStreamClocks
{
    /// <summary>The streams by stream number.</summary>
    private readonly ReadOnlySpan<AviStream> _streams;

    /// <summary>The chunks seen of each stream.</summary>
    private readonly Span<int> _chunks;

    /// <summary>The units seen of each stream.</summary>
    private readonly Span<double> _units;

    /// <summary>Initializes a new instance of the <see cref="AviStreamClocks"/> struct.</summary>
    /// <param name="streams">The streams by stream number.</param>
    /// <param name="chunks">Zeroed counts, one for each stream.</param>
    /// <param name="units">Zeroed unit totals, one for each stream.</param>
    internal AviStreamClocks(ReadOnlySpan<AviStream> streams, Span<int> chunks, Span<double> units)
    {
        _streams = streams;
        _chunks = chunks;
        _units = units;
    }

    /// <summary>Gets the end in seconds of the latest chunk of any stream.</summary>
    internal double End { get; private set; }

    /// <summary>Counts a chunk of stream data.</summary>
    /// <param name="number">The stream number from the chunk's code.</param>
    /// <param name="offset">The file offset of the chunk's data.</param>
    /// <param name="length">The bytes of data.</param>
    /// <returns>The packet, or <see langword="null"/> when the stream is not exposed or the chunk is empty.</returns>
    internal AviPacket? Count(int number, long offset, int length)
    {
        if (number >= _streams.Length || _streams[number] is not { Track: { } track, Timing: var timing })
        {
            return null;
        }

        var ordinal = _chunks[number];
        var units = timing.UnitsOf(length);
        var time = timing.Seconds(timing.Start + _units[number]);
        var duration = timing.Seconds(units);
        _chunks[number] = ordinal + 1;
        _units[number] += units;

        // An empty chunk repeats the previous picture or marks a dropped one; it takes its place in time but holds nothing to decode.
        if (length == 0)
        {
            return null;
        }

        End = Math.Max(End, time + duration);
        return new(offset, length, track.Index, ordinal, time, duration);
    }
}
