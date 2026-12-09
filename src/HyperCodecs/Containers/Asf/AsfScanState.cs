// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>Gathers the media objects of a data object's payloads, joining the fragments of an object that spans payloads.</summary>
internal ref struct AsfScanState
{
    /// <summary>The milliseconds in a second.</summary>
    private const double MillisecondsPerSecond = 1000;

    /// <summary>The streams by stream number.</summary>
    private readonly ReadOnlySpan<AsfStream> _streams;

    /// <summary>The open object of each stream number.</summary>
    private readonly Span<AsfOpenObject> _open;

    /// <summary>The milliseconds taken off every presentation time.</summary>
    private readonly long _prerollMilliseconds;

    /// <summary>The objects found, in the order their first fragments come.</summary>
    private ContainerPacketBuffer<AsfObject> _objects;

    /// <summary>The fragments found, in file order.</summary>
    private ContainerPacketBuffer<AsfFragment> _fragments;

    /// <summary>Initializes a new instance of the <see cref="AsfScanState"/> struct.</summary>
    /// <param name="streams">The streams by stream number.</param>
    /// <param name="open">Space for the open object of each stream number; it is reset here.</param>
    /// <param name="prerollMilliseconds">The milliseconds taken off every presentation time.</param>
    internal AsfScanState(ReadOnlySpan<AsfStream> streams, Span<AsfOpenObject> open, long prerollMilliseconds)
    {
        _streams = streams;
        _open = open;
        _open.Fill(AsfOpenObject.None);
        _prerollMilliseconds = prerollMilliseconds;
        _objects = new();
        _fragments = new();
    }

    /// <summary>Adds a payload that holds a part of a media object, or all of it.</summary>
    /// <param name="payload">The payload. Payloads of streams that are not exposed, and payloads that do not fit the object they claim to be part of, are left out.</param>
    internal void AddFragment(in AsfPayload payload)
    {
        var stream = _streams[payload.Stream];
        if (stream.Track is not { } track || !FitsObject(payload))
        {
            return;
        }

        ref var open = ref _open[payload.Stream];
        if (!Continues(open, payload))
        {
            // A payload that is not the first of an object and does not carry on an open one lost its first part, so the object cannot be read.
            if (payload.Offset != 0)
            {
                return;
            }

            var size = (int)payload.ObjectSize;
            open = new(payload.ObjectNumber, _objects.Count, 0, -1);
            _objects.Add(new(_fragments.Count, size, track.Index, payload.PacketOffset, TimeOf(payload.TimeMilliseconds), DurationOf(stream, size), IsKeyOf(track, payload)));
        }

        Append(ref open, payload);
    }

    /// <summary>Adds a media object that a payload holds whole.</summary>
    /// <param name="payload">The payload; its object size, offset and number are not used.</param>
    internal void AddWhole(in AsfPayload payload)
    {
        var stream = _streams[payload.Stream];
        if (stream.Track is not { } track || payload.Length == 0)
        {
            return;
        }

        var time = TimeOf(payload.TimeMilliseconds);
        _objects.Add(new(_fragments.Count, payload.Length, track.Index, payload.PacketOffset, time, DurationOf(stream, payload.Length), IsKeyOf(track, payload)) { IsComplete = true });
        _fragments.Add(new(payload.FileOffset, payload.Length, 0, -1));
    }

    /// <summary>Drops the objects that never completed and hands over the rest.</summary>
    /// <returns>The objects and fragments; the caller owns the arrays and this state must not be used again.</returns>
    internal AsfScanResult Finish()
    {
        var objects = _objects.Items;
        var kept = 0;
        var end = 0.0;
        for (var index = 0; index < _objects.Count; index++)
        {
            if (!objects[index].IsComplete)
            {
                continue;
            }

            objects[kept] = objects[index];
            end = Math.Max(end, objects[index].Time + objects[index].Duration);
            kept++;
        }

        return new(objects, kept, _fragments.Items, end);
    }

    /// <summary>Gives the arrays back to the pool, for a scan that failed.</summary>
    internal readonly void Return()
    {
        _objects.Return();
        _fragments.Return();
    }

    /// <summary>Checks that a payload can be part of the object it names.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>Whether the payload holds bytes, the object has a size that fits a packet and the payload lies inside the object.</returns>
    private static bool FitsObject(in AsfPayload payload) =>
        payload.Length > 0 && payload.ObjectSize is > 0 and <= int.MaxValue && (ulong)payload.Offset + (uint)payload.Length <= payload.ObjectSize;

    /// <summary>Checks whether decoding can start at an object: any sound object, whatever the file flags, or a flagged key frame.</summary>
    /// <param name="track">The object's track.</param>
    /// <param name="payload">The payload that starts the object.</param>
    /// <returns>Whether the object is a key.</returns>
    private static bool IsKeyOf(MediaTrack track, in AsfPayload payload) => payload.IsKey || track.Kind == MediaTrackKind.Audio;

    /// <summary>Gets how long an object lasts: the stream's frame time, else its bytes at the stream's rate, else nothing.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="length">The bytes in the object.</param>
    /// <returns>The seconds.</returns>
    private static double DurationOf(in AsfStream stream, int length) => stream switch
    {
        { FrameSeconds: > 0 } => stream.FrameSeconds,
        { BytesPerSecond: > 0 } => length / stream.BytesPerSecond,
        _ => 0,
    };

    /// <summary>Checks whether a payload carries on a stream's open object: the next bytes of the same object.</summary>
    /// <param name="open">The stream's open object.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>Whether the payload carries on the object.</returns>
    private readonly bool Continues(in AsfOpenObject open, in AsfPayload payload) =>
        open.ObjectIndex >= 0 && open.ObjectNumber == payload.ObjectNumber && open.Received == payload.Offset && _objects.Items[open.ObjectIndex].Length == payload.ObjectSize;

    /// <summary>Converts a presentation time to seconds from the start of playback.</summary>
    /// <param name="milliseconds">The presentation time, preroll included.</param>
    /// <returns>The seconds.</returns>
    private readonly double TimeOf(uint milliseconds) => (milliseconds - _prerollMilliseconds) / MillisecondsPerSecond;

    /// <summary>Adds a payload's data as the next fragment of a stream's open object, and closes the object when it is whole.</summary>
    /// <param name="open">The stream's open object.</param>
    /// <param name="payload">The payload.</param>
    private void Append(ref AsfOpenObject open, in AsfPayload payload)
    {
        var index = _fragments.Count;
        _fragments.Add(new(payload.FileOffset, payload.Length, (int)payload.Offset, -1));
        if (open.LastFragment >= 0)
        {
            _fragments.Items[open.LastFragment] = _fragments.Items[open.LastFragment] with { Next = index };
        }

        var received = open.Received + payload.Length;
        ref var item = ref _objects.Items[open.ObjectIndex];
        if (received == item.Length)
        {
            item = item with { IsComplete = true };
            open = AsfOpenObject.None;
            return;
        }

        open = open with { Received = received, LastFragment = index };
    }
}
