// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Half sample motion compensation (ISO/IEC 14496-2 section 7.6.2.1).</summary>
internal static class Mpeg4HalfPixel
{
    /// <summary>The bit of the fraction that says the horizontal position is half way between samples.</summary>
    internal const int HorizontalHalf = 1;

    /// <summary>The bit of the fraction that says the vertical position is half way between samples.</summary>
    internal const int VerticalHalf = 2;

    /// <summary>The offset that rounds the average of four samples up.</summary>
    private const int QuadRounding = 2;

    /// <summary>The right shift that divides by four.</summary>
    private const int QuadShift = 2;

    /// <summary>Predicts a block from a window of the reference.</summary>
    /// <param name="window">The reference samples with one more column and row than the block, so a stride of one more than the block width.</param>
    /// <param name="destination">The picture samples, starting at the block's first sample.</param>
    /// <param name="shape">The size of the block and the distance between picture rows.</param>
    /// <param name="fraction">The half sample bits of the position: <see cref="HorizontalHalf"/> and <see cref="VerticalHalf"/>.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    internal static void Predict(scoped ReadOnlySpan<byte> window, scoped Span<byte> destination, in Mpeg4BlockShape shape, int fraction, Mpeg4Averaging averaging)
    {
        var windowStride = shape.Width + 1;
        var rounding = averaging == Mpeg4Averaging.PutRoundingDown ? 0 : 1;
        var average = averaging == Mpeg4Averaging.Average;
        var below = (fraction & VerticalHalf) != 0 ? windowStride : 0;
        var right = (fraction & HorizontalHalf) != 0 ? 1 : 0;
        for (var row = 0; row < shape.Height; row++)
        {
            var source = window.Slice(row * windowStride, windowStride + below);
            var target = destination.Slice(row * shape.Stride, shape.Width);
            for (var column = 0; column < shape.Width; column++)
            {
                var value = Interpolate(source, column, right, below, rounding);
                target[column] = (byte)(average ? (target[column] + value + 1) >> 1 : value);
            }
        }
    }

    /// <summary>Interpolates one sample.</summary>
    /// <param name="source">The window starting at the row of the sample.</param>
    /// <param name="column">The column of the sample.</param>
    /// <param name="right">1 when the position is half way to the next column, otherwise 0.</param>
    /// <param name="below">The row stride when the position is half way to the next row, otherwise 0.</param>
    /// <param name="rounding">1 for the rounding that rounds up, 0 for the rounding that rounds down.</param>
    /// <returns>The interpolated sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Interpolate(scoped ReadOnlySpan<byte> source, int column, int right, int below, int rounding)
    {
        var first = source[column];
        if (below == 0)
        {
            return right == 0 ? first : (first + source[column + 1] + rounding) >> 1;
        }

        return right == 0
            ? (first + source[column + below] + rounding) >> 1
            : (first + source[column + 1] + source[column + below] + source[column + below + 1] + QuadRounding - (1 - rounding)) >> QuadShift;
    }
}
