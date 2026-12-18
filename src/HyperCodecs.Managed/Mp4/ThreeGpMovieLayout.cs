// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mp4;

/// <summary>The measured box payload sizes for a movie with its index before the media data.</summary>
/// <param name="MovieBytes">The payload size of the movie box.</param>
/// <param name="TrackBytes">The payload size of the track box.</param>
/// <param name="MediaBytes">The payload size of the media box.</param>
/// <param name="MediaInformationBytes">The payload size of the media information box.</param>
/// <param name="SampleTableBytes">The payload size of the sample table box.</param>
/// <param name="ChunkOffset">The offset of the first sample from the start of the file.</param>
/// <param name="WideOffset">Whether the index contains a 64-bit chunk offset.</param>
internal readonly record struct ThreeGpMovieLayout(
    ulong MovieBytes,
    ulong TrackBytes,
    ulong MediaBytes,
    ulong MediaInformationBytes,
    ulong SampleTableBytes,
    ulong ChunkOffset,
    bool WideOffset)
{
    /// <summary>The size of the file type payload with two compatible brands.</summary>
    internal const int FileTypePayloadBytes = sizeof(uint) * 4;

    /// <summary>Measures the file, using a 64-bit offset only when the index puts the chunk beyond 32 bits.</summary>
    /// <param name="statistics">The measured media lengths and counts.</param>
    /// <returns>The layout of the movie and its first chunk.</returns>
    internal static ThreeGpMovieLayout Measure(in ThreeGpSampleStatistics statistics)
    {
        var narrow = Measure(in statistics, wideOffset: false);
        return narrow.ChunkOffset <= uint.MaxValue ? narrow : Measure(in statistics, wideOffset: true);
    }

    /// <summary>Measures the movie using the given chunk offset field width.</summary>
    /// <param name="statistics">The measured media lengths and counts.</param>
    /// <param name="wideOffset">Whether the index contains a 64-bit chunk offset.</param>
    /// <returns>The corresponding file layout.</returns>
    private static ThreeGpMovieLayout Measure(in ThreeGpSampleStatistics statistics, bool wideOffset)
    {
        var sampleTable = ThreeGpH263SampleTable.Measure(in statistics, wideOffset);
        var mediaInformation = Mp4VideoHeaders.VideoHeaderSize + Mp4VideoHeaders.DataInformationSize + Mp4BoxOutput.Size(sampleTable);
        var media = Mp4VideoHeaders.MediaHeaderSize(statistics.Duration) + Mp4VideoHeaders.VideoHandlerSize + Mp4BoxOutput.Size(mediaInformation);
        var track = Mp4VideoHeaders.TrackHeaderSize(statistics.Duration) + Mp4BoxOutput.Size(media);
        var movie = Mp4VideoHeaders.MovieHeaderSize(statistics.Duration) + Mp4BoxOutput.Size(track);
        var chunkOffset = Mp4BoxOutput.Size(FileTypePayloadBytes) + Mp4BoxOutput.Size(movie) + (uint)Mp4BoxOutput.HeaderLength(statistics.MediaBytes);
        return new(movie, track, media, mediaInformation, sampleTable, chunkOffset, wideOffset);
    }
}
