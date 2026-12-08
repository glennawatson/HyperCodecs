// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Tiff;

/// <summary>The seekable JPEG page's segment grid and TIFF color interpretation.</summary>
/// <param name="Grid">The on-disk strip or tile tables.</param>
/// <param name="Geometry">The visible and stored segment sizes.</param>
/// <param name="Color">The container's color interpretation.</param>
/// <param name="Sampling">The required horizontal and vertical luma factors.</param>
internal readonly record struct TiffStreamJpegLayout(TiffStreamSegmentGrid Grid, TiffGeometry Geometry, JpegColor Color, ImageSize Sampling)
{
    /// <summary>Checks the tags for the eight-bit sequential profile of TIFF Technical Note 2.</summary>
    /// <param name="directory">The first directory of the seekable image.</param>
    /// <param name="size">The visible page size.</param>
    /// <param name="cancellationToken">Cancels metadata reads.</param>
    /// <returns>The validated layout.</returns>
    /// <exception cref="InvalidDataException">The TIFF tile dimensions are not valid.</exception>
    internal static async ValueTask<TiffStreamJpegLayout> ReadAsync(TiffStreamDirectory directory, ImageSize size, CancellationToken cancellationToken)
    {
        var count = directory.GetScalar(TiffStreamTag.SamplesPerPixel, 1);
        var color = TiffJpegLayout.ReadColor(directory.GetScalar(TiffStreamTag.Photometric, ulong.MaxValue), count);
        CheckOrder(directory);
        var grid = TiffStreamSegmentGrid.Read(directory, size, 1);
        var geometry = new TiffGeometry(size, grid.Width, grid.Height, grid.Tiled);
        if (grid.Tiled && (!TiffGeometry.IsTileDimension((uint)grid.Width) || !TiffGeometry.IsTileDimension((uint)grid.Height)))
        {
            throw new InvalidDataException("TIFF tile dimensions must be positive multiples of 16.");
        }

        var scratch = directory.Scratch;
        await TiffStreamSamples.RequireEightBitAsync(directory, (int)count, scratch, cancellationToken).ConfigureAwait(false);
        var sampling = color == JpegColor.LumaChroma
            ? await ReadLumaChromaAsync(directory, scratch, cancellationToken).ConfigureAwait(false)
            : new ImageSize(1, 1);
        return new(grid, geometry, color, sampling);
    }

    /// <summary>Rejects TIFF transforms that are not part of the supported JPEG profile.</summary>
    /// <param name="directory">The first directory of the seekable image.</param>
    /// <exception cref="NotSupportedException">The sample arrangement or transform is not supported.</exception>
    private static void CheckOrder(in TiffStreamDirectory directory)
    {
        if (directory.GetScalar(TiffStreamTag.PlanarConfiguration, 1) != 1 || directory.GetScalar(TiffStreamTag.FillOrder, 1) != 1
            || directory.GetScalar(TiffStreamTag.Predictor, 1) != 1 || directory.FindField(TiffStreamTag.ExtraSamples).HasValue)
        {
            throw new NotSupportedException("TIFF JPEG requires chunky samples without extra channels, prediction or bit reversal.");
        }
    }

    /// <summary>Reads the optional color tags and checks the JPEG conversion and sampling.</summary>
    /// <param name="directory">The selected directory.</param>
    /// <param name="scratch">Separate space for the two rational arrays.</param>
    /// <param name="cancellationToken">Cancels tag reads.</param>
    /// <returns>The declared factors, or the TIFF default of 2 by 2.</returns>
    private static async ValueTask<ImageSize> ReadLumaChromaAsync(TiffStreamDirectory directory, Memory<byte> scratch, CancellationToken cancellationToken)
    {
        const int CoefficientBytes = TiffRedGreenBlue8.Components * sizeof(ulong);
        var coefficients = await directory.ReadValuesAsync(TiffStreamTag.LumaChromaCoefficients, TiffFieldType.Rational, scratch[..CoefficientBytes], cancellationToken)
            .ConfigureAwait(false);
        var references = await directory.ReadValuesAsync(TiffStreamTag.ReferenceBlackWhite, TiffFieldType.Rational, scratch[CoefficientBytes..], cancellationToken)
            .ConfigureAwait(false);
        TiffJpegLayout.CheckLumaChroma(directory.Header, directory.GetScalar(TiffStreamTag.LumaChromaPositioning, 1), coefficients.Span, references.Span);

        const int FactorCount = 2;
        var factors = await directory.ReadValuesAsync(TiffStreamTag.LumaChromaSubsampling, TiffFieldType.Short, scratch[..(FactorCount * sizeof(ushort))], cancellationToken)
            .ConfigureAwait(false);
        return factors.IsEmpty
            ? new(TiffLumaChromaFormat.DefaultSampling, TiffLumaChromaFormat.DefaultSampling)
            : TiffJpegLayout.ValidateSampling(directory.Header.ReadUInt16(factors.Span), directory.Header.ReadUInt16(factors.Span[sizeof(ushort)..]));
    }
}
