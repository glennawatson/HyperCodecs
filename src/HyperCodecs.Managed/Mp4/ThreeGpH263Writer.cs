// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Mp4;

/// <summary>Writes already encoded H.263 pictures as a single video track in a 3GP file.</summary>
public static class ThreeGpH263Writer
{
    /// <summary>The lowest QCIF H.263 level.</summary>
    private const byte QcifLevel = 10;

    /// <summary>The lowest CIF H.263 level.</summary>
    private const byte CifLevel = 20;

    /// <summary>The CIF H.263 level for the standard picture rate.</summary>
    private const byte CifFullRateLevel = 30;

    /// <summary>The highest CIF H.263 level with the standard picture clock.</summary>
    private const byte CifHighRateLevel = 40;

    /// <summary>The alternative level for QCIF or smaller pictures.</summary>
    private const byte QcifAlternativeLevel = 45;

    /// <summary>The CIF H.263 level that supports a custom picture clock.</summary>
    private const byte CifCustomClockLevel = 50;

    /// <summary>The H.263 level for pictures up to 720 by 288.</summary>
    private const byte WidePictureLevel = 60;

    /// <summary>The H.263 level for pictures up to 720 by 576.</summary>
    private const byte FullPictureLevel = 70;

    /// <summary>The QCIF luma picture width.</summary>
    private const int QcifWidth = 176;

    /// <summary>The QCIF luma picture height.</summary>
    private const int QcifHeight = 144;

    /// <summary>The CIF luma picture width.</summary>
    private const int CifWidth = QcifWidth * 2;

    /// <summary>The CIF luma picture height.</summary>
    private const int CifHeight = QcifHeight * 2;

    /// <summary>The maximum width before and at H.263 level 70.</summary>
    private const int WidePictureWidth = 720;

    /// <summary>The maximum height at H.263 level 70.</summary>
    private const int FullPictureHeight = CifHeight * 2;

    /// <summary>Writes a 3GP file with its sample index before the encoded pictures.</summary>
    /// <param name="track">The coded dimensions, media clock and actual H.263 profile and level.</param>
    /// <param name="samples">One encoded picture per sample, in decode and display order. Keep the samples and their bytes unchanged during the call.</param>
    /// <param name="destination">The writer at the start of the standalone file.</param>
    /// <param name="cancellationToken">Cancels sizing or writing. Cancellation during writing can leave partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The clock, profile, level or dimensions are invalid.</exception>
    /// <exception cref="ArgumentException">There are no samples, a duration is zero or a sample does not begin with an H.263 picture.</exception>
    /// <remarks>The caller supplies pictures that conform to the signalled profile and level. The writer does not decode or reorder them.</remarks>
    public static void Write(H263ThreeGpTrack track, ReadOnlySpan<H263ThreeGpSample> samples, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateTrack(in track);
        if (samples.IsEmpty)
        {
            throw new ArgumentException("A 3GP video track must have a sample.", nameof(samples));
        }

        var statistics = MeasureSamples(samples, cancellationToken);
        var layout = ThreeGpMovieLayout.Measure(in statistics);
        WriteFileType(destination);
        WriteMovie(destination, in track, samples, in statistics, in layout, cancellationToken);
        Mp4BoxOutput.WriteHeader(destination, Mp4Boxes.Mdat, statistics.MediaBytes);
        foreach (var sample in samples)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Write(sample.Data.Span);
        }
    }

    /// <summary>Checks the media clock and Annex X configuration fields before writing any boxes.</summary>
    /// <param name="track">The track to validate.</param>
    /// <exception cref="ArgumentOutOfRangeException">The clock, profile, level or coded dimensions are invalid.</exception>
    private static void ValidateTrack(in H263ThreeGpTrack track)
    {
        ArgumentOutOfRangeException.ThrowIfZero(track.TimeScale, nameof(track));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(track.Profile, H263Format.HighestAnnexXProfile, nameof(track));
        var fitsLevel = track.Level switch
        {
            QcifLevel or QcifAlternativeLevel => FitsPictureLimit(in track, QcifWidth, QcifHeight),
            CifLevel or CifFullRateLevel or CifHighRateLevel or CifCustomClockLevel => FitsPictureLimit(in track, CifWidth, CifHeight),
            WidePictureLevel => FitsPictureLimit(in track, WidePictureWidth, CifHeight),
            FullPictureLevel => FitsPictureLimit(in track, WidePictureWidth, FullPictureHeight),
            _ => false,
        };
        if (!fitsLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(track), "The 3GP track has an invalid H.263 level or exceeds its Annex X picture dimensions.");
        }
    }

    /// <summary>Checks the picture dimensions against a level's maximum dimensions.</summary>
    /// <param name="track">The coded dimensions.</param>
    /// <param name="maximumWidth">The greatest permitted width.</param>
    /// <param name="maximumHeight">The greatest permitted height.</param>
    /// <returns>Whether both dimensions are positive and fit the level.</returns>
    private static bool FitsPictureLimit(in H263ThreeGpTrack track, int maximumWidth, int maximumHeight) =>
        (uint)(track.Width - 1) < (uint)maximumWidth && (uint)(track.Height - 1) < (uint)maximumHeight;

    /// <summary>Measures the sample tables and total media length without accumulating per-sample state.</summary>
    /// <param name="samples">The samples in decode order.</param>
    /// <param name="cancellationToken">Cancels measuring the samples.</param>
    /// <returns>The sample table counts and media extent.</returns>
    /// <exception cref="ArgumentException">The duration or picture prefix is invalid.</exception>
    private static ThreeGpSampleStatistics MeasureSamples(ReadOnlySpan<H263ThreeGpSample> samples, CancellationToken cancellationToken)
    {
        var timingRuns = 0;
        var syncSamples = 0;
        var commonSize = samples[0].Data.Length;
        var previousDuration = 0U;
        ulong duration = 0;
        ulong bytes = 0;
        foreach (var sample in samples)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sample.Duration == 0 || !HasPictureHeader(sample.Data.Span))
            {
                throw new ArgumentException("Every 3GP H.263 sample must have a positive duration and begin with a picture header.", nameof(samples));
            }

            timingRuns += sample.Duration == previousDuration ? 0 : 1;
            syncSamples += sample.IsSync ? 1 : 0;
            commonSize = sample.Data.Length == commonSize ? commonSize : 0;
            previousDuration = sample.Duration;
            duration += sample.Duration;
            bytes += (uint)sample.Data.Length;
        }

        return new(samples.Length, timingRuns, syncSamples, commonSize, duration, bytes);
    }

    /// <summary>Checks that a sample starts with an H.263 picture.</summary>
    /// <param name="data">The encoded sample bytes.</param>
    /// <returns>Whether the bytes can contain a picture header.</returns>
    private static bool HasPictureHeader(ReadOnlySpan<byte> data) =>
        data.Length >= H263PictureHeader.FixedHeaderBytes && H263PictureHeader.HasStartPrefix(BinaryPrimitives.ReadUInt32BigEndian(data));

    /// <summary>Writes the 3GP Basic profile and ISO base-media compatibility brands.</summary>
    /// <param name="destination">The output for the file type box.</param>
    private static void WriteFileType(IBufferWriter<byte> destination)
    {
        var payload = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Ftyp, ThreeGpMovieLayout.FileTypePayloadBytes);
        "3gp9"u8.CopyTo(payload);
        "3gp9isom"u8.CopyTo(payload[sizeof(ulong)..]);
        destination.Advance(Mp4Boxes.HeaderSize + payload.Length);
    }

    /// <summary>Writes the movie, its video track and the sample tables.</summary>
    /// <param name="destination">The output for the movie box.</param>
    /// <param name="track">The coded picture layout and media clock.</param>
    /// <param name="samples">The samples in decode order.</param>
    /// <param name="statistics">The measured sample counts.</param>
    /// <param name="layout">The measured file layout.</param>
    /// <param name="cancellationToken">Cancels writing the sample tables.</param>
    private static void WriteMovie(
        IBufferWriter<byte> destination,
        in H263ThreeGpTrack track,
        ReadOnlySpan<H263ThreeGpSample> samples,
        in ThreeGpSampleStatistics statistics,
        in ThreeGpMovieLayout layout,
        CancellationToken cancellationToken)
    {
        Mp4BoxOutput.WriteHeader(destination, Mp4Boxes.Moov, layout.MovieBytes);
        Mp4VideoHeaders.WriteMovieHeader(destination, track.TimeScale, statistics.Duration);
        Mp4BoxOutput.WriteHeader(destination, Mp4Boxes.Trak, layout.TrackBytes);
        Mp4VideoHeaders.WriteTrackHeader(destination, track.Width, track.Height, statistics.Duration);
        Mp4BoxOutput.WriteHeader(destination, Mp4Boxes.Mdia, layout.MediaBytes);
        Mp4VideoHeaders.WriteMediaHeaders(destination, track.TimeScale, statistics.Duration);
        Mp4BoxOutput.WriteHeader(destination, Mp4Boxes.Minf, layout.MediaInformationBytes);
        Mp4VideoHeaders.WriteVideoInformation(destination);
        Mp4BoxOutput.WriteHeader(destination, Mp4Boxes.Stbl, layout.SampleTableBytes);
        ThreeGpH263SampleTable.Write(destination, in track, samples, in statistics, in layout, cancellationToken);
    }
}
