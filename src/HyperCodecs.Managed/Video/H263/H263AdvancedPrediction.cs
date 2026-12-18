// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.H263;

/// <summary>Reconstructs the luma and shared chroma predictions used by Annexes F and J.</summary>
internal static class H263AdvancedPrediction
{
    /// <summary>The luma and chroma transform block side.</summary>
    internal const int BlockSide = H263Format.MacroblockSide / BlocksPerSide;

    /// <summary>The luma transform blocks along each macroblock edge.</summary>
    private const int BlocksPerSide = 2;

    /// <summary>The number of pixels contributed by a remote vector in one row.</summary>
    private const int HalfBlock = BlockSide / 2;

    /// <summary>The sum of the local and remote weights in Figures F.2 to F.4.</summary>
    private const int WeightTotal = 8;

    /// <summary>The rounding offset for the weighted average.</summary>
    private const int WeightRounding = WeightTotal / 2;

    /// <summary>Checks the local vectors against their extended-header reference limits.</summary>
    /// <param name="reference">The selected reference picture.</param>
    /// <param name="position">The macroblock receiving the predicted samples.</param>
    /// <param name="vectors">The coded luma displacements.</param>
    /// <param name="fourVectors">Whether the transmitted displacements address 8x8 regions.</param>
    /// <param name="motion">The picture's motion range.</param>
    /// <exception cref="InvalidDataException">A vector points beyond its allowed reference range.</exception>
    internal static void ValidateMotion(VideoFrame reference, H263MacroblockPosition position, in H263LumaMotion vectors, bool fourVectors, H263PictureMotion motion)
    {
        if (!motion.UsesExtendedHeader)
        {
            return;
        }

        const int MacroblockSide = H263Format.MacroblockSide;
        var limited = motion.Mode == H263MotionMode.ExtendedLimited;
        var left = position.Column * MacroblockSide;
        var top = position.Row * MacroblockSide;
        var count = fourVectors ? H263ResidualBlocks.LumaBlocks : 1;
        var side = fourVectors ? BlockSide : MacroblockSide;
        for (var block = 0; block < count; block++)
        {
            var bounds = H263MotionBounds.ForExtended(reference.Width, reference.Height, left + ((block % BlocksPerSide) * side), top + ((block / BlocksPerSide) * side), side, limited);
            if (!bounds.Contains(vectors.Block(block)))
            {
                throw new InvalidDataException("The H.263 motion vector exceeds its reference limits.");
            }
        }
    }

    /// <summary>Writes the luma prediction and both chroma predictions for a macroblock.</summary>
    /// <param name="reference">The preceding reconstructed picture.</param>
    /// <param name="destination">The picture being reconstructed.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="vectors">The local luma vectors.</param>
    /// <param name="neighbours">The neighbouring inter macroblocks, including skips.</param>
    /// <param name="motion">The prediction rounding and boundary rules.</param>
    internal static void Predict(
        VideoFrame reference,
        VideoFrame destination,
        H263MacroblockPosition position,
        in H263LumaMotion vectors,
        in H263MotionNeighbours neighbours,
        H263PictureMotion motion)
    {
        var uniform = H263LumaMotion.FromSingle(vectors.TopLeft);
        if (vectors == uniform && (neighbours.Left ?? uniform) == uniform
            && (neighbours.Above ?? uniform) == uniform && (neighbours.Right ?? uniform) == uniform)
        {
            var lumaBlock = H263PredictionBlock.FromMacroblock(position, H263Format.MacroblockSide);
            H263Motion.PredictPlane(reference.Y, destination.Y, destination.Width, lumaBlock, vectors.TopLeft, motion);
        }
        else
        {
            PredictLuma(reference, destination, position, vectors, neighbours, motion);
        }

        PredictChroma(reference, destination, position, vectors, motion);
    }

    /// <summary>Predicts a macroblock with Annex J's vector rules but without Annex F overlap.</summary>
    /// <param name="reference">The preceding filtered picture.</param>
    /// <param name="destination">The picture being reconstructed.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="vectors">The transmitted luma motion.</param>
    /// <param name="fourVectors">Whether the luma displacements can differ between 8x8 blocks.</param>
    /// <param name="motion">The picture's rounding and boundary rules.</param>
    internal static void PredictUnblended(
        VideoFrame reference,
        VideoFrame destination,
        H263MacroblockPosition position,
        in H263LumaMotion vectors,
        bool fourVectors,
        H263PictureMotion motion)
    {
        var region = H263PredictionBlock.FromMacroblock(position, H263Format.MacroblockSide);
        if (fourVectors)
        {
            for (var index = 0; index < H263ResidualBlocks.LumaBlocks; index++)
            {
                var block = new H263PredictionBlock(region.Left + ((index % BlocksPerSide) * BlockSide), region.Top + ((index / BlocksPerSide) * BlockSide), BlockSide);
                H263Motion.PredictPlane(reference.Y, destination.Y, destination.Width, block, vectors.Block(index), motion);
            }
        }
        else
        {
            H263Motion.PredictPlane(reference.Y, destination.Y, destination.Width, region, vectors.TopLeft, motion);
        }

        PredictChroma(reference, destination, position, vectors, motion);
    }

    /// <summary>Predicts both chroma blocks from Table F.1's shared chroma vector.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="destination">The picture being predicted.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="vectors">The four luma vectors.</param>
    /// <param name="motion">The picture's rounding and boundary rules.</param>
    private static void PredictChroma(VideoFrame reference, VideoFrame destination, H263MacroblockPosition position, in H263LumaMotion vectors, H263PictureMotion motion)
    {
        var chroma = vectors.GetChroma();
        var chromaBlock = H263PredictionBlock.FromMacroblock(position, BlockSide);
        H263Motion.PredictPlane(reference.U, destination.U, destination.ChromaWidth, chromaBlock, chroma, motion);
        H263Motion.PredictPlane(reference.V, destination.V, destination.ChromaWidth, chromaBlock, chroma, motion);
    }

    /// <summary>Predicts the four luma blocks with their individual remote predictors.</summary>
    /// <param name="reference">The preceding reconstructed picture.</param>
    /// <param name="destination">The picture being reconstructed.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="vectors">The local luma vectors.</param>
    /// <param name="neighbours">The available macroblocks around this macroblock.</param>
    /// <param name="motion">The prediction rounding and boundary rules.</param>
    private static void PredictLuma(
        VideoFrame reference,
        VideoFrame destination,
        H263MacroblockPosition position,
        in H263LumaMotion vectors,
        in H263MotionNeighbours neighbours,
        H263PictureMotion motion)
    {
        var left = position.Column * H263Format.MacroblockSide;
        var top = position.Row * H263Format.MacroblockSide;
        var leftNeighbour = neighbours.Left ?? new(vectors.TopLeft, vectors.TopLeft, vectors.BottomLeft, vectors.BottomLeft);
        var upperNeighbour = neighbours.Above ?? new(vectors.TopLeft, vectors.TopRight, vectors.TopLeft, vectors.TopRight);
        var rightNeighbour = neighbours.Right ?? new(vectors.TopRight, vectors.TopRight, vectors.BottomRight, vectors.BottomRight);
        var upperLeftOverlap = new H263LumaOverlap(leftNeighbour.TopRight, upperNeighbour.BottomLeft, vectors.TopRight, vectors.BottomLeft);
        var upperRightOverlap = new H263LumaOverlap(vectors.TopLeft, upperNeighbour.BottomRight, rightNeighbour.TopLeft, vectors.BottomRight);
        var lowerLeftOverlap = new H263LumaOverlap(leftNeighbour.BottomRight, vectors.TopLeft, vectors.BottomRight, vectors.BottomLeft);
        var lowerRightOverlap = new H263LumaOverlap(vectors.BottomLeft, vectors.TopRight, rightNeighbour.BottomLeft, vectors.BottomRight);
        PredictBlock(reference, destination, new(left, top, BlockSide), vectors.TopLeft, upperLeftOverlap, motion);
        PredictBlock(reference, destination, new(left + BlockSide, top, BlockSide), vectors.TopRight, upperRightOverlap, motion);
        PredictBlock(reference, destination, new(left, top + BlockSide, BlockSide), vectors.BottomLeft, lowerLeftOverlap, motion);
        PredictBlock(reference, destination, new(left + BlockSide, top + BlockSide, BlockSide), vectors.BottomRight, lowerRightOverlap, motion);
    }

    /// <summary>Predicts one 8x8 luma block, blending remote copies only where their vectors differ.</summary>
    /// <param name="reference">The reference luma plane and dimensions.</param>
    /// <param name="destination">The picture receiving the block.</param>
    /// <param name="block">The prediction square in luma pixels.</param>
    /// <param name="vector">The local vector.</param>
    /// <param name="remote">The four surrounding vectors.</param>
    /// <param name="motion">The prediction rounding and boundary rules.</param>
    private static void PredictBlock(
        VideoFrame reference,
        VideoFrame destination,
        H263PredictionBlock block,
        H263MotionVector vector,
        in H263LumaOverlap remote,
        H263PictureMotion motion)
    {
        H263Motion.PredictPlane(reference.Y, destination.Y, destination.Width, block, vector, motion);
        if (remote == new H263LumaOverlap(vector, vector, vector, vector))
        {
            return;
        }

        Span<byte> vertical = stackalloc byte[BlockSide];
        Span<byte> horizontal = stackalloc byte[BlockSide];
        var stride = destination.Width;
        var leftIsLocal = remote.Left == vector;
        var rightIsLocal = remote.Right == vector;
        for (var row = 0; row < BlockSide; row++)
        {
            var absoluteRow = block.Top + row;
            var target = destination.Y.AsSpan((absoluteRow * stride) + block.Left, BlockSide);
            var verticalVector = row < HalfBlock ? remote.Above : remote.Below;
            if (verticalVector == vector)
            {
                target.CopyTo(vertical);
            }
            else
            {
                PredictRemoteRow(reference, block.Left, absoluteRow, verticalVector, vertical, motion.RoundsDown);
            }

            if (leftIsLocal)
            {
                target[..HalfBlock].CopyTo(horizontal);
            }
            else
            {
                PredictRemoteRow(reference, block.Left, absoluteRow, remote.Left, horizontal[..HalfBlock], motion.RoundsDown);
            }

            if (rightIsLocal)
            {
                target[HalfBlock..].CopyTo(horizontal[HalfBlock..]);
            }
            else
            {
                PredictRemoteRow(reference, block.Left + HalfBlock, absoluteRow, remote.Right, horizontal[HalfBlock..], motion.RoundsDown);
            }

            BlendRow(target, vertical, horizontal, row);
        }
    }

    /// <summary>Samples a single remote vector with reference edge extension.</summary>
    /// <param name="reference">The source frame and its luma width.</param>
    /// <param name="left">The unshifted first column.</param>
    /// <param name="top">The unshifted row.</param>
    /// <param name="vector">The remote displacement.</param>
    /// <param name="row">Receives the samples.</param>
    /// <param name="roundsDown">Whether interpolation uses the smaller rounding offsets.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PredictRemoteRow(VideoFrame reference, int left, int top, H263MotionVector vector, Span<byte> row, bool roundsDown) =>
        H263MotionEdges.PredictRow(reference.Y, row, reference.Width, left + (vector.X >> 1), top + (vector.Y >> 1), vector, roundsDown);

    /// <summary>Combines local and remote samples with the weights in Figures F.2 to F.4.</summary>
    /// <param name="local">The local motion prediction, replaced with the blend.</param>
    /// <param name="vertical">The samples from the nearest vertical edge's predictor.</param>
    /// <param name="horizontal">The samples from the nearest horizontal edge's predictor.</param>
    /// <param name="row">The row inside the current luma block.</param>
    private static void BlendRow(Span<byte> local, ReadOnlySpan<byte> vertical, ReadOnlySpan<byte> horizontal, int row)
    {
        ReadOnlySpan<byte> verticalWeights =
        [
            2, 2, 2, 2, 2, 2, 2, 2,
            1, 1, 2, 2, 2, 2, 1, 1,
            1, 1, 1, 1, 1, 1, 1, 1,
            1, 1, 1, 1, 1, 1, 1, 1,
        ];
        ReadOnlySpan<byte> horizontalWeights = [2, 2, 1, 1, 1, 1, 2, 2, 2, 1, 1, 1, 1, 1, 1, 2];
        var distanceFromEdge = Math.Min(row, BlockSide - 1 - row);
        var verticalRow = verticalWeights.Slice(distanceFromEdge * BlockSide, BlockSide);
        var horizontalRow = distanceFromEdge == 0 ? horizontalWeights[BlockSide..] : horizontalWeights[..BlockSide];
        for (var column = 0; column < BlockSide; column++)
        {
            var verticalWeight = verticalRow[column];
            var horizontalWeight = horizontalRow[column];
            var sum = (local[column] * (WeightTotal - verticalWeight - horizontalWeight))
                + (vertical[column] * verticalWeight) + (horizontal[column] * horizontalWeight);
            local[column] = (byte)((sum + WeightRounding) / WeightTotal);
        }
    }
}
