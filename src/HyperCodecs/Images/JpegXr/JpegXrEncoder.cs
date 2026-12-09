// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Writes opaque RGB JPEG XR with only the average band and no overlap filtering.</summary>
internal static class JpegXrEncoder
{
    /// <summary>The largest predictor row kept on the stack.</summary>
    private const int LocalColumns = 64;

    /// <summary>Bounds one presence code and three levels, refinements and signs in the supported profile.</summary>
    private const int MaximumBlockBytes = 15;

    /// <summary>Appends an Annex A image using the rounded RGB average of each 16-by-16 block, discarding alpha.</summary>
    /// <param name="pixels">The packed, top-down RGBA8 source without row padding.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="destination">The writer to receive the complete image.</param>
    /// <param name="cancellationToken">Cancels before committing the output or between macroblocks.</param>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel span does not match the dimensions.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        var window = JpegXrWindow.Default(size);
        var reservedLength = checked(JpegXrEncoderHeader.MaximumHeaderBytes + (window.Columns * window.Rows * MaximumBlockBytes));
        var encoded = destination.GetSpan(reservedLength);
        var payload = JpegXrEncoderHeader.Write(encoded, size);
        var output = new JpegXrEntropyOutput(encoded[payload..]);
        WriteTile(ref output, pixels, size, window, cancellationToken);
        var length = payload + output.Finish();
        JpegXrEncoderHeader.SetLength(encoded, length);
        cancellationToken.ThrowIfCancellationRequested();
        destination.Advance(length);
    }

    /// <summary>Allocates predictor storage for one row for the lifetime of the spatial tile.</summary>
    /// <param name="output">The bounded entropy payload writer.</param>
    /// <param name="pixels">The packed source raster.</param>
    /// <param name="size">The visible image size.</param>
    /// <param name="window">The extended macroblock grid.</param>
    /// <param name="cancellationToken">Cancels macroblock encoding.</param>
    private static void WriteTile(
        scoped ref JpegXrEntropyOutput output,
        scoped ReadOnlySpan<byte> pixels,
        ImageSize size,
        JpegXrWindow window,
        CancellationToken cancellationToken)
    {
        var columns = window.Columns;
        if (columns <= LocalColumns)
        {
            Span<JpegXrCoefficients> predictors = stackalloc JpegXrCoefficients[columns];
            WriteRows(ref output, pixels, size, window.Rows, predictors, cancellationToken);
            return;
        }

        var rented = ArrayPool<JpegXrCoefficients>.Shared.Rent(columns);
        try
        {
            WriteRows(ref output, pixels, size, window.Rows, rented.AsSpan(0, columns), cancellationToken);
        }
        finally
        {
            ArrayPool<JpegXrCoefficients>.Shared.Return(rented);
        }
    }

    /// <summary>Encodes macroblocks in raster order and retains a row of previous coefficients for prediction.</summary>
    /// <param name="output">The bounded entropy payload writer.</param>
    /// <param name="pixels">The packed source raster.</param>
    /// <param name="size">The visible image size.</param>
    /// <param name="rows">The number of macroblock rows.</param>
    /// <param name="predictors">The writable row buffer, initially unread.</param>
    /// <param name="cancellationToken">Cancels macroblock encoding.</param>
    private static void WriteRows(
        scoped ref JpegXrEntropyOutput output,
        scoped ReadOnlySpan<byte> pixels,
        ImageSize size,
        int rows,
        scoped Span<JpegXrCoefficients> predictors,
        CancellationToken cancellationToken)
    {
        var luma = JpegXrAverageEntropy.CreateModel();
        var chroma = JpegXrAverageEntropy.CreateModel();
        for (var row = 0; row < rows; row++)
        {
            var upperLeft = default(JpegXrCoefficients);
            var left = default(JpegXrCoefficients);
            for (var column = 0; column < predictors.Length; column++)
            {
                var top = row == 0 ? default : predictors[column];
                var predictor = JpegXrCoefficients.Predict(left, top, upperLeft, column, row);
                var current = JpegXrEncoderSamples.Read(pixels, size, column, row, cancellationToken);
                var differences = new JpegXrCoefficients(current.Y - predictor.Y, current.U - predictor.U, current.V - predictor.V);
                JpegXrAverageEntropyEncoder.Write(ref output, differences, ref luma, ref chroma);
                predictors[column] = current;
                upperLeft = top;
                left = current;
                if (column % JpegXrAverageEntropy.ContextPeriod != 0 && column != predictors.Length - 1)
                {
                    continue;
                }

                luma = JpegXrAverageEntropy.AdaptTable(luma);
                chroma = JpegXrAverageEntropy.AdaptTable(chroma);
            }
        }
    }
}
