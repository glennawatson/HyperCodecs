// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Reads a scan header and reconstructs samples using T.81 Annex H.</summary>
/// <param name="Predictor">The prediction rule selected in the scan header.</param>
/// <param name="PointTransform">The number of low bits omitted by the encoder.</param>
/// <param name="InitialPrediction">The predictor at the start of a scan or restart interval.</param>
internal readonly record struct JpegLosslessScan(int Predictor, int PointTransform, int InitialPrediction)
{
    /// <summary>The component identifier and entropy table selector width.</summary>
    internal const int SelectorBytes = 2;

    /// <summary>The length of the component count, predictor, reserved field and point transform.</summary>
    private const int HeaderBytes = 4;

    /// <summary>The maximum predictor specified by Annex H.</summary>
    private const int MaximumPredictor = 7;

    /// <summary>Selects the upper neighbour.</summary>
    private const int Above = 2;

    /// <summary>Selects the upper-left neighbour.</summary>
    private const int AboveLeft = 3;

    /// <summary>Selects the sum of the left and upper neighbours minus the upper-left neighbour.</summary>
    private const int Gradient = 4;

    /// <summary>Adds half the vertical gradient to the left neighbour.</summary>
    private const int HalfVertical = 5;

    /// <summary>Adds half the horizontal gradient to the upper neighbour.</summary>
    private const int HalfHorizontal = 6;

    /// <summary>Reads and validates the predictor, point transform and component count.</summary>
    /// <param name="header">The scan header payload.</param>
    /// <param name="precision">The original sample depth.</param>
    /// <param name="componentCount">The frame component count.</param>
    /// <returns>The lossless prediction parameters.</returns>
    /// <exception cref="InvalidDataException">The scan header, predictor or point transform is invalid.</exception>
    internal static JpegLosslessScan Parse(ReadOnlySpan<byte> header, int precision, int componentCount)
    {
        if (header.Length < HeaderBytes || header[0] < 1 || header[0] > componentCount
            || header.Length != HeaderBytes + (header[0] * SelectorBytes))
        {
            throw new InvalidDataException("Invalid JPEG lossless scan length.");
        }

        var predictor = header[^(HeaderBytes - 1)];
        var transform = header[^1];
        if (predictor is < 1 or > MaximumPredictor || header[^SelectorBytes] != 0 || transform >= precision)
        {
            throw new InvalidDataException("Invalid JPEG lossless prediction or point transform.");
        }

        return new(predictor, transform, 1 << (precision - transform - 1));
    }

    /// <summary>Applies the prediction rule to already reconstructed neighbours.</summary>
    /// <param name="plane">The samples including prior rows.</param>
    /// <param name="index">The sample index.</param>
    /// <param name="stride">The samples per row.</param>
    /// <param name="firstColumn">Whether the sample is the first on its line.</param>
    /// <param name="firstRow">Whether this is the first sample row after a predictor reset.</param>
    /// <returns>The unbounded mathematical prediction.</returns>
    internal int Predict(ReadOnlySpan<ushort> plane, int index, int stride, bool firstColumn, bool firstRow)
    {
        if (firstRow)
        {
            return firstColumn ? InitialPrediction : plane[index - 1];
        }

        var above = plane[index - stride];
        if (firstColumn)
        {
            return above;
        }

        var left = plane[index - 1];
        var diagonal = plane[index - stride - 1];
        return Predictor switch
        {
            1 => left,
            Above => above,
            AboveLeft => diagonal,
            Gradient => left + above - diagonal,
            HalfVertical => left + ((above - diagonal) >> 1),
            HalfHorizontal => above + ((left - diagonal) >> 1),
            _ => (left + above) >> 1,
        };
    }
}
