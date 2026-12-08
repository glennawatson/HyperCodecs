// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.H263;

/// <summary>Finds one half-pixel displacement for a macroblock.</summary>
internal static class H263MotionSearch
{
    /// <summary>The first local search radius, in half-pixel units.</summary>
    private const int InitialStep = 16;

    /// <summary>The first local search radius when the vector can extend beyond the baseline range.</summary>
    private const int UnrestrictedInitialStep = 32;

    /// <summary>Searches around the co-located block and the median predictor, refining the best match to a half pixel.</summary>
    /// <param name="source">The picture being encoded.</param>
    /// <param name="reference">The previous reconstructed picture.</param>
    /// <param name="position">The macroblock being matched.</param>
    /// <param name="predictor">The vector derived from neighbouring macroblocks.</param>
    /// <param name="motion">The picture's motion vector and interpolation rules.</param>
    /// <returns>The selected displacement.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static H263MotionVector Find(VideoFrame source, VideoFrame reference, H263MacroblockPosition position, H263MotionVector predictor, H263PictureMotion motion) =>
        Find(source, reference, H263PredictionBlock.FromMacroblock(position, H263Format.MacroblockSide), predictor, motion);

    /// <summary>Searches for the lowest luma error in one prediction region.</summary>
    /// <param name="source">The picture being encoded.</param>
    /// <param name="reference">The preceding reconstruction.</param>
    /// <param name="block">The region in luma pixels.</param>
    /// <param name="predictor">The vector predicted from adjacent blocks.</param>
    /// <param name="motion">The vector coding and interpolation rules.</param>
    /// <returns>The selected displacement.</returns>
    internal static H263MotionVector Find(VideoFrame source, VideoFrame reference, H263PredictionBlock block, H263MotionVector predictor, H263PictureMotion motion)
    {
        var bounds = GetBounds(reference, block, predictor, motion);
        var region = new SearchRegion(source, reference, block, bounds, motion);
        var best = ScoreInterior(region, default, int.MaxValue);
        if (best.Error == 0)
        {
            return default;
        }

        if (predictor != default)
        {
            best = Better(region, best, predictor);
        }

        var firstStep = motion.ExtendsReference ? UnrestrictedInitialStep : InitialStep;
        for (var step = firstStep; step != 0 && best.Error != 0; step >>= 1)
        {
            best = Refine(region, best, step);
        }

        return best.Vector;
    }

    /// <summary>Compares a row with its whole-pixel or interpolated reference.</summary>
    /// <param name="source">The current row's samples.</param>
    /// <param name="reference">The packed reference plane.</param>
    /// <param name="offset">The first sample in the reference row.</param>
    /// <param name="halfColumn">One for horizontal interpolation or zero.</param>
    /// <param name="halfRow">The stride for vertical interpolation or zero.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    /// <param name="vectorize">Whether to compare with vectors.</param>
    /// <returns>The sum of absolute differences.</returns>
    internal static int RowError(ReadOnlySpan<byte> source, ReadOnlySpan<byte> reference, int offset, int halfColumn, int halfRow, bool roundsDown, bool vectorize)
    {
        if (vectorize)
        {
            var prediction = H263MotionRows.Predict(reference, offset, halfColumn, halfRow, roundsDown, source.Length == Vector64<byte>.Count);
            return H263MotionRows.AbsoluteError(source, prediction);
        }

        var error = 0;
        if ((halfColumn | halfRow) == 0)
        {
            var predicted = reference.Slice(offset, source.Length);
            for (var column = 0; column < source.Length; column++)
            {
                error += Math.Abs(source[column] - predicted[column]);
            }

            return error;
        }

        for (var column = 0; column < source.Length; column++)
        {
            error += Math.Abs(source[column] - H263Motion.Interpolate(reference, offset + column, halfColumn, halfRow, roundsDown));
        }

        return error;
    }

    /// <summary>Finds the intersection of the picture's component and edge-extension limits.</summary>
    /// <param name="reference">The preceding reference plane and dimensions.</param>
    /// <param name="block">The region addressed by the vector.</param>
    /// <param name="predictor">The vector predictor for Table 14 coding.</param>
    /// <param name="motion">The mode deciding which constraints apply.</param>
    /// <returns>The legal ranges of both components.</returns>
    private static H263MotionBounds GetBounds(VideoFrame reference, H263PredictionBlock block, H263MotionVector predictor, H263PictureMotion motion)
    {
        var tableRange = ClassicBounds(predictor, motion.Mode);
        if (!motion.UsesExtendedHeader || !motion.ExtendsReference)
        {
            return tableRange;
        }

        var permitted = H263MotionBounds.ForExtended(reference.Width, reference.Height, block.Left, block.Top, block.Side, motion.Mode == H263MotionMode.ExtendedLimited);
        return motion.UsesExtendedVectors ? permitted : new(
            new(Math.Max(tableRange.Minimum.X, permitted.Minimum.X), Math.Max(tableRange.Minimum.Y, permitted.Minimum.Y)),
            new(Math.Min(tableRange.Maximum.X, permitted.Maximum.X), Math.Min(tableRange.Maximum.Y, permitted.Maximum.Y)));
    }

    /// <summary>Gets the component intervals used with the Table 14 differences.</summary>
    /// <param name="predictor">The predicted vector.</param>
    /// <param name="mode">The motion vector mode.</param>
    /// <returns>The reachable components.</returns>
    private static H263MotionBounds ClassicBounds(H263MotionVector predictor, H263MotionMode mode)
    {
        var left = H263MotionRange.Minimum(predictor.X, mode);
        var top = H263MotionRange.Minimum(predictor.Y, mode);
        const int Span = H263MotionRange.IntervalMask;
        return new(new(left, top), new(left + Span, top + Span));
    }

    /// <summary>Checks the eight neighbours of the current match at this scale.</summary>
    /// <param name="region">The source and reference region.</param>
    /// <param name="best">The best match so far.</param>
    /// <param name="step">The distance to the next candidate.</param>
    /// <returns>The best match seen after this step.</returns>
    private static Match Refine(in SearchRegion region, Match best, int step)
    {
        var (centerColumn, centerRow) = best.Vector;
        for (var row = centerRow - step; row <= centerRow + step; row += step)
        {
            for (var column = centerColumn - step; column <= centerColumn + step; column += step)
            {
                if (column != centerColumn || row != centerRow)
                {
                    best = Better(region, best, new(column, row));
                }
            }
        }

        return best;
    }

    /// <summary>Compares a legal vector with the current match.</summary>
    /// <param name="region">The source and reference region.</param>
    /// <param name="best">The best match so far.</param>
    /// <param name="vector">The candidate vector.</param>
    /// <returns>The match with the smaller error.</returns>
    private static Match Better(in SearchRegion region, Match best, H263MotionVector vector)
    {
        if (!region.Bounds.Contains(vector))
        {
            return best;
        }

        var interior = FitsPicture(region, vector);
        if (!interior && !region.Motion.ExtendsReference)
        {
            return best;
        }

        var candidate = interior ? ScoreInterior(region, vector, best.Error) : ScoreEdge(region, vector, best.Error);
        return candidate.Error < best.Error ? candidate : best;
    }

    /// <summary>Checks that all predicted samples lie in the reference picture.</summary>
    /// <param name="region">The source and reference region.</param>
    /// <param name="vector">The candidate vector.</param>
    /// <returns>Whether the candidate fits.</returns>
    private static bool FitsPicture(in SearchRegion region, H263MotionVector vector)
    {
        var (horizontal, vertical) = vector;
        var (left, top, side) = region.Block;
        return horizontal >= -(left << 1) && vertical >= -(top << 1)
            && horizontal <= ((region.Source.Width - left - side) << 1)
            && vertical <= ((region.Source.Height - top - side) << 1);
    }

    /// <summary>Scores a vector by absolute differences, stopping once it cannot win.</summary>
    /// <param name="region">The source and reference region.</param>
    /// <param name="vector">The candidate vector.</param>
    /// <param name="limit">The best error found so far.</param>
    /// <returns>The candidate and its error or the error at the stopping point.</returns>
    private static Match ScoreInterior(in SearchRegion region, H263MotionVector vector, int limit)
    {
        var stride = region.Source.Width;
        var (left, top, side) = region.Block;
        var current = (top * stride) + left;
        var reference = current + ((vector.Y >> 1) * stride) + (vector.X >> 1);
        var halfColumn = vector.X & 1;
        var halfRow = (vector.Y & 1) * stride;
        var error = 0;
        for (var row = 0; row < side && error < limit; row++)
        {
            error += RowError(region.Source.Y.AsSpan(current, side), region.Reference.Y, reference, halfColumn, halfRow, region.Motion.RoundsDown, Vector128.IsHardwareAccelerated);
            current += stride;
            reference += stride;
        }

        return new(vector, error);
    }

    /// <summary>Scores a vector whose prediction repeats samples on the picture boundary.</summary>
    /// <param name="region">The source and reference region.</param>
    /// <param name="vector">The candidate vector.</param>
    /// <param name="limit">The best error found so far.</param>
    /// <returns>The candidate and its error or the error at the stopping point.</returns>
    private static Match ScoreEdge(in SearchRegion region, H263MotionVector vector, int limit)
    {
        var stride = region.Source.Width;
        var (left, top, side) = region.Block;
        var current = (top * stride) + left;
        var referenceLeft = left + (vector.X >> 1);
        var referenceTop = top + (vector.Y >> 1);
        Span<byte> predicted = stackalloc byte[H263Format.MacroblockSide];
        predicted = predicted[..side];
        var error = 0;
        for (var row = 0; row < side && error < limit; row++)
        {
            H263MotionEdges.PredictRow(region.Reference.Y, predicted, stride, referenceLeft, referenceTop + row, vector, region.Motion.RoundsDown);
            error += RowError(region.Source.Y.AsSpan(current, side), predicted, 0, 0, 0, roundsDown: false, Vector128.IsHardwareAccelerated);
            current += stride;
        }

        return new(vector, error);
    }

    /// <summary>The block and the plane in which to search.</summary>
    /// <param name="Source">The picture being encoded.</param>
    /// <param name="Reference">The previous reconstruction.</param>
    /// <param name="Block">The prediction region.</param>
    /// <param name="Bounds">The legal components on each axis.</param>
    /// <param name="Motion">The vector and interpolation rules for the picture.</param>
    private readonly record struct SearchRegion(VideoFrame Source, VideoFrame Reference, H263PredictionBlock Block, H263MotionBounds Bounds, H263PictureMotion Motion);

    /// <summary>A motion vector and its luma error.</summary>
    /// <param name="Vector">The displacement that was compared.</param>
    /// <param name="Error">The sum of absolute differences.</param>
    private readonly record struct Match(H263MotionVector Vector, int Error);
}
