// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The first page's validated metadata needed to decode a segment.</summary>
/// <param name="Size">The displayed buffer dimensions in stored order.</param>
/// <param name="Grid">The strip or tile geometry and source tables.</param>
/// <param name="Samples">The packed input channels.</param>
/// <param name="Compression">The numeric TIFF compression code.</param>
/// <param name="HorizontalPrediction">Whether each row was horizontally differenced.</param>
internal readonly record struct TiffStreamLayout(
    ImageSize Size,
    TiffStreamSegmentGrid Grid,
    TiffStreamSamples Samples,
    uint Compression,
    bool HorizontalPrediction)
{
    /// <summary>The predictor tag for horizontal differencing.</summary>
    private const ulong HorizontalPredictor = 2;

    /// <summary>Validates the storage layout before allocating a segment buffer.</summary>
    /// <param name="directory">The first page's directory.</param>
    /// <param name="size">The dimensions in stored order.</param>
    /// <param name="cancellationToken">Cancels directory reads.</param>
    /// <returns>The streaming layout.</returns>
    /// <exception cref="NotSupportedException">The page uses a compression or prediction method that cannot be streamed.</exception>
    internal static async ValueTask<TiffStreamLayout> ReadAsync(
        TiffStreamDirectory directory,
        ImageSize size,
        CancellationToken cancellationToken)
    {
        var (compression, predictor) = ReadCoding(directory);
        var grid = TiffStreamSegmentGrid.Read(directory, size, 1);
        var samples = await TiffStreamSamples.ReadAsync(directory, directory.Scratch, cancellationToken).ConfigureAwait(false);
        return new(size, grid, samples, compression, predictor);
    }

    /// <summary>Reads the compression and predictor supported by the seekable readers.</summary>
    /// <param name="directory">The first page's directory.</param>
    /// <returns>The segment coding and whether row differencing is applied.</returns>
    /// <exception cref="NotSupportedException">The compression or predictor cannot be streamed.</exception>
    internal static TiffStreamLayoutCoding ReadCoding(in TiffStreamDirectory directory)
    {
        var compression = directory.GetScalar(TiffStreamTag.Compression, 1);
        var predictor = directory.GetScalar(TiffStreamTag.Predictor, 1);
        if (compression > uint.MaxValue || !TiffCompression.IsPackedSampleCompression((uint)compression) || predictor is not (1 or HorizontalPredictor))
        {
            throw new NotSupportedException("TIFF compression or prediction is not supported for streaming.");
        }

        return new((uint)compression, predictor == HorizontalPredictor);
    }
}
