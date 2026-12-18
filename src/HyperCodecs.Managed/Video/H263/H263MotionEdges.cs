// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Repeats the nearest coded sample for motion prediction outside the reference picture (H.263 Annex D.1).</summary>
internal static class H263MotionEdges
{
    /// <summary>Copies a predicted row using edge extension before interpolation.</summary>
    /// <param name="source">The packed reference plane.</param>
    /// <param name="destination">The samples to write in the predicted row.</param>
    /// <param name="stride">The reference plane width.</param>
    /// <param name="referenceLeft">The integer part of the first reference column.</param>
    /// <param name="referenceTop">The integer part of the reference row.</param>
    /// <param name="vector">The vector with the horizontal and vertical half-pixel flags.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    internal static void PredictRow(ReadOnlySpan<byte> source, Span<byte> destination, int stride, int referenceLeft, int referenceTop, H263MotionVector vector, bool roundsDown)
    {
        var lastRow = (source.Length / stride) - 1;
        var top = Math.Clamp(referenceTop, 0, lastRow);
        var bottom = Math.Clamp(referenceTop + (vector.Y & 1), 0, lastRow);
        var upper = source.Slice(top * stride, stride);
        var lower = source.Slice(bottom * stride, stride);
        var halfColumn = vector.X & 1;
        var firstInside = Math.Clamp(-referenceLeft, 0, destination.Length);
        var endInside = Math.Clamp(stride - halfColumn - referenceLeft, firstInside, destination.Length);
        if (firstInside != 0)
        {
            destination[..firstInside].Fill(H263Motion.RoundInterpolated((upper[0] + lower[0]) << 1, roundsDown, diagonal: false));
        }

        if (endInside != destination.Length)
        {
            destination[endInside..].Fill(H263Motion.RoundInterpolated((upper[^1] + lower[^1]) << 1, roundsDown, diagonal: false));
        }

        var inside = destination[firstInside..endInside];
        if (inside.IsEmpty)
        {
            return;
        }

        var sourceStart = referenceLeft + firstInside;
        if (top == bottom && halfColumn == 0)
        {
            upper.Slice(sourceStart, inside.Length).CopyTo(inside);
            return;
        }

        Interpolate(upper[sourceStart..], lower[sourceStart..], inside, halfColumn, roundsDown, halfColumn != 0 && top != bottom);
    }

    /// <summary>Interpolates the samples with both horizontal taps inside the picture.</summary>
    /// <param name="upper">The first contributing reference row.</param>
    /// <param name="lower">The second contributing row, or the first row again.</param>
    /// <param name="destination">The output range that does not need horizontal clamping.</param>
    /// <param name="halfColumn">One when the next column contributes to the reference.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    /// <param name="diagonal">Whether both axes interpolate between distinct positions.</param>
    private static void Interpolate(ReadOnlySpan<byte> upper, ReadOnlySpan<byte> lower, Span<byte> destination, int halfColumn, bool roundsDown, bool diagonal)
    {
        for (var column = 0; column < destination.Length; column++)
        {
            var right = column + halfColumn;
            destination[column] = H263Motion.RoundInterpolated(upper[column] + upper[right] + lower[column] + lower[right], roundsDown, diagonal);
        }
    }
}
