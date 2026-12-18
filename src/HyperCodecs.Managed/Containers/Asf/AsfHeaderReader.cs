// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>Reads the header object of an ASF file: its file properties, streams and extended stream properties.</summary>
internal static class AsfHeaderReader
{
    /// <summary>The bytes of the header object before its sub-objects: the identifier, the size, the sub-object count and two reserved bytes.</summary>
    private const int PrefixLength = 30;

    /// <summary>Reads the header object.</summary>
    /// <param name="window">The file.</param>
    /// <param name="start">The offset of the file's first byte.</param>
    /// <param name="streams">Receives the streams by stream number; it must hold <see cref="AsfStream.Slots"/> entries that are all default.</param>
    /// <returns>What the header says.</returns>
    /// <exception cref="InvalidDataException">The file does not start with a whole header object, has no usable file properties, or has no stream this library exposes.</exception>
    internal static AsfHeader Read(FileWindow window, long start, Span<AsfStream> streams)
    {
        if (AsfObjectHeader.Read(window, start, window.Length) is not { } header || header.Identifier != AsfGuids.Header || header.Size < PrefixLength || !header.FitsWithin(window.Length))
        {
            throw new InvalidDataException("The file does not start with a whole ASF header object.");
        }

        Span<double> frameSeconds = stackalloc double[AsfStream.Slots];
        Span<int> numbers = stackalloc int[AsfStream.Slots];
        AsfFileProperties? properties = null;
        List<MediaTrack> tracks = [];
        var end = header.Next;
        for (var child = AsfObjectHeader.Read(window, start + PrefixLength, end); child is { } current && current.FitsWithin(end); child = AsfObjectHeader.Read(window, current.Next, end))
        {
            ReadChild(window, current, tracks, ref properties, frameSeconds, streams, numbers);
        }

        if (properties is not { } fileProperties || tracks.Count == 0)
        {
            throw new InvalidDataException("The ASF header has no file properties or no stream this library reads.");
        }

        var seekTrack = SeekTrackOf(tracks);
        ApplyFrameSeconds(streams, numbers[..tracks.Count], frameSeconds);
        return new(fileProperties, [.. tracks], numbers[seekTrack], seekTrack, end);
    }

    /// <summary>Reads one sub-object of the header object.</summary>
    /// <param name="window">The file.</param>
    /// <param name="child">The sub-object, which must lie within the header object.</param>
    /// <param name="tracks">Receives the track the sub-object adds, when it adds one.</param>
    /// <param name="properties">Receives the file properties when the sub-object holds them.</param>
    /// <param name="frameSeconds">Receives the seconds a media object lasts for the streams that say.</param>
    /// <param name="streams">Receives the stream the sub-object describes.</param>
    /// <param name="numbers">Receives the stream number of the track the sub-object adds.</param>
    private static void ReadChild(
        FileWindow window,
        AsfObjectHeader child,
        List<MediaTrack> tracks,
        ref AsfFileProperties? properties,
        Span<double> frameSeconds,
        Span<AsfStream> streams,
        Span<int> numbers)
    {
        if (child.Identifier == AsfGuids.FileProperties)
        {
            var length = (int)Math.Min(child.Size - AsfObjectHeader.Length, AsfFileProperties.DataLength);
            properties = AsfFileProperties.Read(window.Get(child.Data, length)[..length]);
        }
        else if (child.Identifier == AsfGuids.HeaderExtension)
        {
            AsfHeaderExtensionReader.Read(window, child, frameSeconds);
        }
        else if (child.Identifier == AsfGuids.StreamProperties)
        {
            AddStream(window, child, tracks, streams, numbers);
        }
    }

    /// <summary>Reads a stream properties object into the table of streams.</summary>
    /// <param name="window">The file.</param>
    /// <param name="header">The object.</param>
    /// <param name="tracks">Receives the track when the stream is exposed; a stream number that is already taken is not.</param>
    /// <param name="streams">The streams by stream number.</param>
    /// <param name="numbers">Receives the stream number of each track.</param>
    private static void AddStream(FileWindow window, AsfObjectHeader header, List<MediaTrack> tracks, Span<AsfStream> streams, Span<int> numbers)
    {
        if (AsfStreamReader.Read(window, header, tracks.Count) is not { } numbered || streams[numbered.Number].Track is not null)
        {
            return;
        }

        streams[numbered.Number] = numbered.Stream;
        numbers[tracks.Count] = numbered.Number;
        tracks.Add(numbered.Track);
    }

    /// <summary>Gives each stream the seconds its media objects last.</summary>
    /// <param name="streams">The streams by stream number.</param>
    /// <param name="numbers">The stream number of each track.</param>
    /// <param name="frameSeconds">The seconds a media object lasts by stream number, 0 where the header does not say.</param>
    private static void ApplyFrameSeconds(Span<AsfStream> streams, ReadOnlySpan<int> numbers, ReadOnlySpan<double> frameSeconds)
    {
        foreach (var number in numbers)
        {
            streams[number] = streams[number] with { FrameSeconds = frameSeconds[number] };
        }
    }

    /// <summary>Finds the track seeks follow.</summary>
    /// <param name="tracks">The tracks, at least one.</param>
    /// <returns>The index of the first picture track, or of the first track when there is none.</returns>
    private static int SeekTrackOf(List<MediaTrack> tracks)
    {
        foreach (var track in tracks)
        {
            if (track.Kind == MediaTrackKind.Video)
            {
                return track.Index;
            }
        }

        return 0;
    }
}
