// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds small ISO base media files with the tracks and sample tables a test describes.</summary>
internal static class Mp4TestFile
{
    /// <summary>The bytes of a box header.</summary>
    private const int HeaderSize = 8;

    /// <summary>The length of the movie in seconds.</summary>
    private const uint MovieSeconds = 10;

    /// <summary>The default length of each sample in ticks.</summary>
    private const int DefaultDuration = 1000;

    /// <summary>The bytes of the movie header after its time scale and duration.</summary>
    private const int MovieHeaderTail = 80;

    /// <summary>The bytes of the track header after its duration.</summary>
    private const int TrackHeaderTail = 60;

    /// <summary>The bytes of the handler name and reserved fields after the handler type.</summary>
    private const int HandlerTail = 13;

    /// <summary>Builds a file with a file type box, the sample data and the movie box.</summary>
    /// <param name="tracks">The tracks.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] Build(params Mp4TestTrack[] tracks) => Build(new Mp4TestMovie(tracks));

    /// <summary>Builds a file with a file type box, the sample data, the movie box and the boxes after it.</summary>
    /// <param name="movie">The movie.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] Build(Mp4TestMovie movie)
    {
        var fileType = Mp4TestBoxes.Box("ftyp", Mp4TestBoxes.Text("isom"), Mp4TestBoxes.Number(0), Mp4TestBoxes.Text("isom"));
        var data = new List<byte>();
        List<byte[]> movieParts = [];
        if (!movie.OmitHeader)
        {
            movieParts.Add(movie.HeaderOverride ?? BuildMovieHeader(movie));
        }

        foreach (var track in movie.Tracks)
        {
            var offsets = WriteSamples(track, data, fileType.Length + HeaderSize);
            movieParts.Add(BuildTrack(track, offsets));
        }

        movieParts.AddRange(movie.Extras);
        var head = Mp4TestBoxes.Join(fileType, Mp4TestBoxes.Box("mdat", [.. data]), Mp4TestBoxes.Box("moov", [.. movieParts]));
        return Mp4TestBoxes.Join(head, movie.Trailing);
    }

    /// <summary>Writes the sample bytes of a track and works out where its chunks start.</summary>
    /// <param name="track">The track.</param>
    /// <param name="data">Receives the sample bytes.</param>
    /// <param name="dataStart">The file offset of the first byte of the sample data.</param>
    /// <returns>The file offset of each chunk.</returns>
    private static long[] WriteSamples(Mp4TestTrack track, List<byte> data, int dataStart)
    {
        var perChunk = track.SamplesPerChunk == 0 ? Math.Max(track.Sizes.Length, 1) : track.SamplesPerChunk;
        List<long> offsets = [];
        for (var sample = 0; sample < track.Sizes.Length; sample++)
        {
            if (sample % perChunk == 0)
            {
                offsets.Add(dataStart + data.Count);
            }

            data.AddRange(Enumerable.Repeat((byte)(sample + 1), track.Sizes[sample]));
        }

        return [.. offsets];
    }

    /// <summary>Builds the movie header.</summary>
    /// <param name="movie">The movie.</param>
    /// <returns>The box.</returns>
    private static byte[] BuildMovieHeader(Mp4TestMovie movie) =>
        movie.WideHeader
            ? Mp4TestBoxes.FullBox(
                "mvhd",
                1,
                0,
                Mp4TestBoxes.Long(0),
                Mp4TestBoxes.Long(0),
                Mp4TestBoxes.Number(movie.Scale),
                Mp4TestBoxes.Long(movie.Scale * MovieSeconds),
                Mp4TestBoxes.Zeros(MovieHeaderTail))
            : Mp4TestBoxes.FullBox("mvhd", 0, 0, Mp4TestBoxes.Number(0, 0, movie.Scale, movie.Scale * MovieSeconds), Mp4TestBoxes.Zeros(MovieHeaderTail));

    /// <summary>Builds a track box.</summary>
    /// <param name="track">The track.</param>
    /// <param name="offsets">The file offset of each chunk.</param>
    /// <returns>The box.</returns>
    private static byte[] BuildTrack(Mp4TestTrack track, long[] offsets)
    {
        var wide = track.HeaderVersion != 0;
        var duration = (long)track.MediaScale * track.Sizes.Length;
        var trackHeader = track.TrackHeader ?? BuildTrackHeader(track, duration);
        var mediaHeader = wide
            ? Mp4TestBoxes.FullBox("mdhd", 1, 0, Mp4TestBoxes.Long(0), Mp4TestBoxes.Long(0), Mp4TestBoxes.Number((uint)track.MediaScale), Mp4TestBoxes.Long(duration))
            : Mp4TestBoxes.FullBox("mdhd", 0, 0, Mp4TestBoxes.Number(0, 0, (uint)track.MediaScale, (uint)duration));
        var handler = Mp4TestBoxes.FullBox("hdlr", 0, 0, Mp4TestBoxes.Number(0), Mp4TestBoxes.Text(track.Handler), Mp4TestBoxes.Zeros(HandlerTail));
        var media = Mp4TestBoxes.Box("mdia", mediaHeader, handler, Mp4TestBoxes.Box("minf", BuildSampleTable(track, offsets)));
        var edits = track.EditsOverride ?? (track.Edits.Length == 0 ? [] : BuildEdits(track));
        return Mp4TestBoxes.Box("trak", trackHeader, edits, media);
    }

    /// <summary>Builds the track header.</summary>
    /// <param name="track">The track.</param>
    /// <param name="duration">The length of the track in media ticks.</param>
    /// <returns>The box.</returns>
    private static byte[] BuildTrackHeader(Mp4TestTrack track, long duration) =>
        track.HeaderVersion != 0
            ? Mp4TestBoxes.FullBox(
                "tkhd",
                1,
                0,
                Mp4TestBoxes.Long(0),
                Mp4TestBoxes.Long(0),
                Mp4TestBoxes.Number((uint)track.Identifier, 0),
                Mp4TestBoxes.Long(duration),
                Mp4TestBoxes.Zeros(TrackHeaderTail))
            : Mp4TestBoxes.FullBox("tkhd", 0, 0, Mp4TestBoxes.Number(0, 0, (uint)track.Identifier, 0, (uint)duration), Mp4TestBoxes.Zeros(TrackHeaderTail));

    /// <summary>Builds the edit box of a track.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The box.</returns>
    private static byte[] BuildEdits(Mp4TestTrack track)
    {
        List<byte[]> entries = [Mp4TestBoxes.Number((uint)track.Edits.Length)];
        foreach (var edit in track.Edits)
        {
            entries.Add(track.WideEdits
                ? Mp4TestBoxes.Join(Mp4TestBoxes.Long(edit.Segment), Mp4TestBoxes.Long(edit.MediaTime), Mp4TestBoxes.Number(1))
                : Mp4TestBoxes.Join(Mp4TestBoxes.Number((uint)edit.Segment), Mp4TestBoxes.Signed((int)edit.MediaTime), Mp4TestBoxes.Number(1)));
        }

        return Mp4TestBoxes.Box("edts", Mp4TestBoxes.FullBox("elst", track.WideEdits ? 1 : 0, 0, [.. entries]));
    }

    /// <summary>Builds the decoding time to sample box.</summary>
    /// <param name="runs">The runs of samples with the same duration.</param>
    /// <returns>The box.</returns>
    private static byte[] BuildTimes(Mp4TestTimeRun[] runs) =>
        Mp4TestBoxes.FullBox(
            "stts",
            0,
            0,
            Mp4TestBoxes.Number((uint)runs.Length),
            Mp4TestBoxes.Join([.. runs.Select(static run => Mp4TestBoxes.Number((uint)run.Count, (uint)run.Duration))]));

    /// <summary>Builds the sample table of a track.</summary>
    /// <param name="track">The track.</param>
    /// <param name="offsets">The file offset of each chunk.</param>
    /// <returns>The box.</returns>
    private static byte[] BuildSampleTable(Mp4TestTrack track, long[] offsets)
    {
        var perChunk = track.SamplesPerChunk == 0 ? Math.Max(track.Sizes.Length, 1) : track.SamplesPerChunk;
        var runs = track.TimeRuns ?? [new(track.Sizes.Length, DefaultDuration)];
        List<byte[]> parts =
        [
            Mp4TestBoxes.FullBox("stsd", 0, 0, Mp4TestBoxes.Number(1), track.SampleEntry),
            BuildTimes(runs),
            Mp4TestBoxes.FullBox("stsc", 0, 0, Mp4TestBoxes.Number(1, 1, (uint)perChunk, 1)),
            Mp4TestBoxes.FullBox("stsz", 0, 0, Mp4TestBoxes.Number(0, (uint)track.Sizes.Length), Mp4TestBoxes.Signed(track.Sizes)),
            track.WideOffsets
                ? Mp4TestBoxes.FullBox("co64", 0, 0, Mp4TestBoxes.Number((uint)offsets.Length), Mp4TestBoxes.Join([.. offsets.Select(Mp4TestBoxes.Long)]))
                : Mp4TestBoxes.FullBox("stco", 0, 0, Mp4TestBoxes.Number((uint)offsets.Length), Mp4TestBoxes.Number([.. offsets.Select(static offset => (uint)offset)])),
        ];
        if (track.SyncSamples is { } sync)
        {
            parts.Add(Mp4TestBoxes.FullBox("stss", 0, 0, Mp4TestBoxes.Number((uint)sync.Length), Mp4TestBoxes.Signed(sync)));
        }

        if (track.CompositionOffsets is { } composition)
        {
            parts.Add(Mp4TestBoxes.FullBox("ctts", 0, 0, Mp4TestBoxes.Number((uint)composition.Length), Mp4TestBoxes.Join([.. composition.Select(static offset => Mp4TestBoxes.Signed(1, offset))])));
        }

        _ = parts.RemoveAll(part => track.OmittedBoxes.Contains(Mp4TestBoxes.TypeOf(part)));
        parts.AddRange(track.ExtraBoxes);
        return Mp4TestBoxes.Box("stbl", [.. parts]);
    }
}
