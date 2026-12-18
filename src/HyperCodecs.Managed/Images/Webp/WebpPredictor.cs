// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Inverts the block predictor transform of a VP8L image.</summary>
internal static class WebpPredictor
{
    /// <summary>The divisor of the half-strength predictor.</summary>
    private const int HalfDivisor = 2;

    /// <summary>Adds the predicted neighbors to image residuals in scan-line order.</summary>
    /// <param name="output">The residuals and output pixels.</param>
    /// <param name="size">The image dimensions at this transform.</param>
    /// <param name="modes">The prediction mode for each block.</param>
    /// <param name="blockBits">The logarithm of each mode block's edge length.</param>
    /// <param name="cancellationToken">Cancels prediction.</param>
    internal static void Undo(Span<uint> output, ImageSize size, ReadOnlySpan<uint> modes, int blockBits, CancellationToken cancellationToken)
    {
        output[0] = WebpAlphaRedGreenBlue.Add(output[0], WebpAlphaRedGreenBlue.Black);
        for (var x = 1; x < size.Width; x++)
        {
            output[x] = WebpAlphaRedGreenBlue.Add(output[x], output[x - 1]);
        }

        var modeWidth = WebpEntropy.Blocks(size.Width, blockBits);
        for (var y = 1; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = y * size.Width;
            var top = output.Slice(start - size.Width, size.Width);
            var row = output.Slice(start, size.Width);
            var modeRow = modes.Slice((y >> blockBits) * modeWidth, modeWidth);
            UndoRow(row, top, modeRow, blockBits);
        }
    }

    /// <summary>Predicts one row from the row above and the resolved left neighbor.</summary>
    /// <param name="row">The current residual row.</param>
    /// <param name="top">The resolved previous row.</param>
    /// <param name="modes">The active row of block modes.</param>
    /// <param name="blockBits">The logarithm of the block edge length.</param>
    private static void UndoRow(Span<uint> row, ReadOnlySpan<uint> top, ReadOnlySpan<uint> modes, int blockBits)
    {
        row[0] = WebpAlphaRedGreenBlue.Add(row[0], top[0]);
        for (var x = 1; x < row.Length; x++)
        {
            var topRight = x + 1 == top.Length ? row[0] : top[x + 1];
            var mode = (WebpPredictionMode)(byte)(modes[x >> blockBits] >> WebpAlphaRedGreenBlue.GreenShift);
            var predicted = Predict(mode, row[x - 1], top[x - 1], top[x], topRight);
            row[x] = WebpAlphaRedGreenBlue.Add(row[x], predicted);
        }
    }

    /// <summary>Selects the prediction function for a non-border pixel.</summary>
    /// <param name="mode">The block's prediction mode.</param>
    /// <param name="left">The left pixel.</param>
    /// <param name="topLeft">The top-left pixel.</param>
    /// <param name="top">The top pixel.</param>
    /// <param name="topRight">The top-right pixel.</param>
    /// <returns>The predicted ARGB pixel.</returns>
    private static uint Predict(WebpPredictionMode mode, uint left, uint topLeft, uint top, uint topRight) =>
        mode switch
        {
            WebpPredictionMode.Black => WebpAlphaRedGreenBlue.Black,
            WebpPredictionMode.Left => left,
            WebpPredictionMode.Top => top,
            WebpPredictionMode.TopRight => topRight,
            WebpPredictionMode.TopLeft => topLeft,
            WebpPredictionMode.TopAndLeftTopRight => WebpAlphaRedGreenBlue.Average(WebpAlphaRedGreenBlue.Average(left, topRight), top),
            WebpPredictionMode.LeftAndTopLeft => WebpAlphaRedGreenBlue.Average(left, topLeft),
            WebpPredictionMode.LeftAndTop => WebpAlphaRedGreenBlue.Average(left, top),
            WebpPredictionMode.TopLeftAndTop => WebpAlphaRedGreenBlue.Average(topLeft, top),
            _ => PredictNeighbors(mode, left, topLeft, top, topRight),
        };

    /// <summary>Applies predictors that use averages or differences across the neighboring pixels.</summary>
    /// <param name="mode">The block's prediction mode.</param>
    /// <param name="left">The left pixel.</param>
    /// <param name="topLeft">The top-left pixel.</param>
    /// <param name="top">The top pixel.</param>
    /// <param name="topRight">The top-right pixel.</param>
    /// <returns>The predicted ARGB pixel.</returns>
    /// <exception cref="InvalidDataException">The prediction mode is not defined.</exception>
    private static uint PredictNeighbors(WebpPredictionMode mode, uint left, uint topLeft, uint top, uint topRight) =>
        mode switch
        {
            WebpPredictionMode.TopAndTopRight => WebpAlphaRedGreenBlue.Average(top, topRight),
            WebpPredictionMode.FourNeighbors => WebpAlphaRedGreenBlue.Average(WebpAlphaRedGreenBlue.Average(left, topLeft), WebpAlphaRedGreenBlue.Average(top, topRight)),
            WebpPredictionMode.Select => Distance(top, topLeft) < Distance(left, topLeft) ? left : top,
            WebpPredictionMode.ClampFull => Clamp(left, top, topLeft, half: false),
            WebpPredictionMode.ClampHalf => Clamp(WebpAlphaRedGreenBlue.Average(left, top), 0, topLeft, half: true),
            _ => throw new InvalidDataException("Invalid WebP prediction mode."),
        };

    /// <summary>Finds the sum of absolute differences among corresponding channels.</summary>
    /// <param name="first">The first pixel.</param>
    /// <param name="second">The second pixel.</param>
    /// <returns>The sum of the four differences.</returns>
    private static int Distance(uint first, uint second)
    {
        var distance = 0;
        for (var shift = 0; shift <= WebpAlphaRedGreenBlue.AlphaShift; shift += WebpAlphaRedGreenBlue.GreenShift)
        {
            distance += Math.Abs((byte)(first >> shift) - (byte)(second >> shift));
        }

        return distance;
    }

    /// <summary>Applies the specified clamped predictor in each channel.</summary>
    /// <param name="left">The left pixel or the average of left and top.</param>
    /// <param name="top">The top pixel, zero for the half predictor.</param>
    /// <param name="topLeft">The top-left pixel.</param>
    /// <param name="half">Whether to calculate a half-strength correction.</param>
    /// <returns>The predicted pixel.</returns>
    private static uint Clamp(uint left, uint top, uint topLeft, bool half)
    {
        var output = 0U;
        for (var shift = 0; shift <= WebpAlphaRedGreenBlue.AlphaShift; shift += WebpAlphaRedGreenBlue.GreenShift)
        {
            var basis = (byte)(left >> shift);
            var corner = (byte)(topLeft >> shift);
            var delta = half ? (basis - corner) / HalfDivisor : (byte)(top >> shift) - corner;
            output |= (uint)Math.Clamp(basis + delta, 0, WebpAlphaRedGreenBlue.ChannelMask) << shift;
        }

        return output;
    }
}
