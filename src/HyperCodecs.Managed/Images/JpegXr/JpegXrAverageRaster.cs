// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Decodes each macroblock in raster order with one row of average predictors.</summary>
internal static class JpegXrAverageRaster
{
    /// <summary>The largest predictor row held on the stack.</summary>
    private const int LocalColumns = 64;

    /// <summary>Reconstructs the tile, renting the predictor row only for wide images.</summary>
    /// <param name="reader">The bits at the first macroblock of the tile.</param>
    /// <param name="destination">The packed output in display order.</param>
    /// <param name="raster">The stored dimensions, orientation, and plane settings.</param>
    /// <param name="cancellationToken">Cancels macroblock decoding.</param>
    /// <exception cref="InvalidDataException">The declared macroblock grid cannot fit in the tile packet.</exception>
    internal static void Decode(ref MostSignificantBitReader reader, Span<uint> destination, in JpegXrAverageRasterDescription raster, CancellationToken cancellationToken)
    {
        var columns = raster.Window.Columns;
        if ((long)columns * raster.Window.Rows > reader.BitsLeft)
        {
            throw new InvalidDataException("The JPEG XR tile packet cannot contain the declared macroblocks.");
        }

        if (columns <= LocalColumns)
        {
            Span<JpegXrCoefficients> predictors = stackalloc JpegXrCoefficients[columns];
            DecodeRows(ref reader, destination, raster, predictors, cancellationToken);
            return;
        }

        var rented = ArrayPool<JpegXrCoefficients>.Shared.Rent(columns);
        try
        {
            DecodeRows(ref reader, destination, raster, rented.AsSpan(0, columns), cancellationToken);
        }
        finally
        {
            ArrayPool<JpegXrCoefficients>.Shared.Return(rented);
        }
    }

    /// <summary>Preserves adaptive contexts across all rows of the tile.</summary>
    /// <param name="reader">The entropy bits at the first macroblock.</param>
    /// <param name="destination">The packed output in display order.</param>
    /// <param name="raster">The stored grid and display description.</param>
    /// <param name="predictors">One reusable row of quantized predictor values.</param>
    /// <param name="cancellationToken">Cancels macroblock decoding.</param>
    private static void DecodeRows(
        ref MostSignificantBitReader reader,
        Span<uint> destination,
        in JpegXrAverageRasterDescription raster,
        scoped Span<JpegXrCoefficients> predictors,
        CancellationToken cancellationToken)
    {
        var models = new AdaptiveModels(JpegXrAverageEntropy.CreateModel(), JpegXrAverageEntropy.CreateModel());
        for (var y = 0; y < raster.Window.Rows; y++)
        {
            models = DecodeRow(ref reader, destination, raster, predictors, models, y, cancellationToken);
        }
    }

    /// <summary>Reconstructs a row and replaces the prior row's predictors in place.</summary>
    /// <param name="reader">The entropy bits at the start of the row.</param>
    /// <param name="destination">The packed output in display order.</param>
    /// <param name="raster">The stored grid and display description.</param>
    /// <param name="predictors">The previous predictor row, overwritten as each macroblock is decoded.</param>
    /// <param name="models">The entropy contexts inherited from preceding macroblocks.</param>
    /// <param name="y">The row number in the padded grid.</param>
    /// <param name="cancellationToken">Cancels macroblock decoding.</param>
    /// <returns>The entropy contexts for the following row.</returns>
    private static AdaptiveModels DecodeRow(
        ref MostSignificantBitReader reader,
        Span<uint> destination,
        in JpegXrAverageRasterDescription raster,
        scoped Span<JpegXrCoefficients> predictors,
        in AdaptiveModels models,
        int y,
        CancellationToken cancellationToken)
    {
        var (luma, chroma) = models;
        var corner = default(JpegXrCoefficients);
        var left = default(JpegXrCoefficients);
        var rowOrigin = (y * JpegXrWindow.MacroblockEdge) - raster.Window.Top;
        for (var x = 0; x < predictors.Length; x++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var top = y == 0 ? default : predictors[x];
            var residual = JpegXrAverageEntropy.Read(ref reader, ref luma, ref chroma, raster.Plane.Color);
            JpegXrAveragePacket.CheckEnd(ref reader);
            left = JpegXrCoefficients.Add(residual, JpegXrCoefficients.Predict(left, top, corner, x, y));
            predictors[x] = left;
            corner = top;
            var columnOrigin = (x * JpegXrWindow.MacroblockEdge) - raster.Window.Left;
            var block = new JpegXrAveragePixelsMacroblock(raster.Size, raster.Orientation, columnOrigin, rowOrigin);
            JpegXrAveragePixels.Write(destination, block, left, raster.Quantizers, raster.Plane.Scaled);
            if (x % JpegXrAverageEntropy.ContextPeriod != 0 && x != predictors.Length - 1)
            {
                continue;
            }

            luma = JpegXrAverageEntropy.AdaptTable(luma);
            chroma = JpegXrAverageEntropy.AdaptTable(chroma);
        }

        return new(luma, chroma);
    }

    /// <summary>The average entropy contexts carried across macroblock rows.</summary>
    /// <param name="Luma">The model for luma coefficients.</param>
    /// <param name="Chroma">The model shared by both chroma components.</param>
    private readonly record struct AdaptiveModels(JpegXrAverageEntropyAverageModel Luma, JpegXrAverageEntropyAverageModel Chroma);
}
