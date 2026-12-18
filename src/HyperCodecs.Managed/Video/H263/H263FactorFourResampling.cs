// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Applies the fixed weights in H.263 Annex P.5 for doubling or halving both dimensions.</summary>
internal static class H263FactorFourResampling
{
    /// <summary>The contribution of the nearer sample in a quarter-pixel interpolation.</summary>
    private const int NearWeight = 3;

    /// <summary>The shift after summing the two-dimensional quarter-pixel weights.</summary>
    private const int EnlargeShift = 4;

    /// <summary>The shift after summing four equally weighted samples.</summary>
    private const int ReduceShift = 2;

    /// <summary>The rounding bias for an enlarged sample when RTYPE is zero.</summary>
    private const int EnlargeRounding = (1 << (EnlargeShift - 1)) - 1;

    /// <summary>The rounding bias for a reduced sample when RTYPE is zero.</summary>
    private const int ReduceRounding = (1 << (ReduceShift - 1)) - 1;

    /// <summary>Uses a fixed kernel for an unwarped twofold enlargement or reduction with edge extension.</summary>
    /// <param name="reference">The visible reference plane and its coded stride.</param>
    /// <param name="target">The output plane, including its right and bottom padding.</param>
    /// <param name="roundingType">The current picture's RTYPE bit.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>Whether either shape matched and its visible area and right padding were rendered.</returns>
    internal static bool TryResize(in H263WarpPlane reference, in H263WarpPlane target, bool roundingType, CancellationToken cancellationToken)
    {
        var enlarging = (reference.Width << 1) == target.Width && (reference.Height << 1) == target.Height;
        if (!enlarging && ((target.Width << 1) != reference.Width || (target.Height << 1) != reference.Height))
        {
            return false;
        }

        var rounding = (enlarging ? EnlargeRounding : ReduceRounding) + (roundingType ? 1 : 0);
        for (var row = 0; row < target.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var output = target.Samples.AsSpan(row * target.Stride, target.Stride);
            if (enlarging)
            {
                EnlargeRow(reference, row, output[..target.Width], rounding);
            }
            else
            {
                ReduceRow(reference, row, output[..target.Width], rounding);
            }

            output[target.Width..].Fill(output[target.Width - 1]);
        }

        return true;
    }

    /// <summary>Expands one row using its nearest reference row and the clamped neighbor.</summary>
    /// <param name="reference">The plane to sample.</param>
    /// <param name="row">The row in the enlarged picture.</param>
    /// <param name="output">The enlarged visible row.</param>
    /// <param name="rounding">The offset before shifting the weighted sum.</param>
    private static void EnlargeRow(in H263WarpPlane reference, int row, Span<byte> output, int rounding)
    {
        var nearestRow = row >> 1;
        var otherRow = Math.Clamp(nearestRow + ((row & 1) == 0 ? -1 : 1), 0, reference.Height - 1);
        var nearest = reference.Samples.AsSpan(nearestRow * reference.Stride, reference.Width);
        var other = reference.Samples.AsSpan(otherRow * reference.Stride, reference.Width);
        var previous = (NearWeight * nearest[0]) + other[0];
        output[0] = (byte)(((previous << ReduceShift) + rounding) >> EnlargeShift);
        for (var column = 1; column < nearest.Length; column++)
        {
            var current = (NearWeight * nearest[column]) + other[column];
            var boundary = column << 1;
            output[boundary - 1] = (byte)(((NearWeight * previous) + current + rounding) >> EnlargeShift);
            output[boundary] = (byte)(((NearWeight * current) + previous + rounding) >> EnlargeShift);
            previous = current;
        }

        output[^1] = (byte)(((previous << ReduceShift) + rounding) >> EnlargeShift);
    }

    /// <summary>Reduces one row using equal weights for each two-by-two group.</summary>
    /// <param name="reference">The plane to sample.</param>
    /// <param name="row">The row in the reduced picture.</param>
    /// <param name="output">The reduced visible row.</param>
    /// <param name="rounding">The offset before shifting the weighted sum.</param>
    private static void ReduceRow(in H263WarpPlane reference, int row, Span<byte> output, int rounding)
    {
        var start = (row << 1) * reference.Stride;
        var upper = reference.Samples.AsSpan(start, reference.Width);
        var lower = reference.Samples.AsSpan(start + reference.Stride, reference.Width);
        for (var column = 0; column < output.Length; column++)
        {
            var left = column << 1;
            output[column] = (byte)((upper[left] + upper[left + 1] + lower[left] + lower[left + 1] + rounding) >> ReduceShift);
        }
    }
}
