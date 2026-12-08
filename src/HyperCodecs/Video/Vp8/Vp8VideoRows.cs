// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Decodes macroblock rows in bitstream order with bounded row-local predictor state.</summary>
internal static class Vp8VideoRows
{
    /// <summary>The edge length of a macroblock in the current grid.</summary>
    private const int Edge = Vp8Decode.MacroblockEdge;

    /// <summary>The luma prediction subblocks along one macroblock edge.</summary>
    private const int Subblocks = Vp8Modes.BlocksPerEdge;

    /// <summary>The coefficient contexts on a macroblock boundary.</summary>
    private const int Coefficients = Vp8Macroblock.CoefficientContextCount;

    /// <summary>Reconstructs all rows from their assigned coefficient partitions.</summary>
    /// <param name="control">The reader for the frame's control partition.</param>
    /// <param name="partitions">The readers for the independent coefficient partitions.</param>
    /// <param name="work">The borrowed reconstruction state for the frame.</param>
    /// <param name="cancellationToken">Cancels processing between macroblock rows.</param>
    internal static void Decode(
        scoped ref Vp8Boolean control,
        scoped ref Vp8TokenPartitions partitions,
        scoped Vp8VideoFrameWork work,
        CancellationToken cancellationToken)
    {
        var columns = work.Planes.LumaStride / Edge;
        var partitionMask = work.Header.PartitionCount - 1;
        for (var y = 0; y < work.Planes.LumaRows; y += Edge)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = y / Edge;
            ref var tokens = ref Vp8TokenPartitions.Select(ref partitions, row & partitionMask);
            DecodeRow(ref control, ref tokens, work, y, row * columns);
        }
    }

    /// <summary>Reconstructs a macroblock row and updates contexts for the next row.</summary>
    /// <param name="control">The reader for the frame's control partition.</param>
    /// <param name="tokens">The coefficient token reader for the current row.</param>
    /// <param name="work">The borrowed reconstruction state for the frame.</param>
    /// <param name="y">The vertical sample position.</param>
    /// <param name="first">The raster index of the first macroblock of the row.</param>
    private static void DecodeRow(
        scoped ref Vp8Boolean control,
        scoped ref Vp8Boolean tokens,
        scoped Vp8VideoFrameWork work,
        int y,
        int first)
    {
        Span<Vp8BlockMode> leftModes = stackalloc Vp8BlockMode[Subblocks];
        Span<byte> leftCoefficients = stackalloc byte[Coefficients];
        Span<Vp8MotionVector> leftVectors = stackalloc Vp8MotionVector[Subblocks];
        Span<Vp8BlockMode> subblockModes = stackalloc Vp8BlockMode[Vp8Coefficients.BlockSize];
        leftModes.Clear();
        leftCoefficients.Clear();
        leftVectors.Clear();
        var left = default(Vp8MotionBlock);
        var diagonal = default(Vp8MotionBlock);
        var picture = work.Picture;
        for (var column = 0; column < picture.TopBlocks.Length; column++)
        {
            var above = picture.TopBlocks[column];
            var input = new Vp8MacroblockInput(
                picture,
                work.Planes,
                new(column * Edge, y, Edge, picture.Stride),
                new(
                    picture.TopModes.AsSpan(column * Subblocks, Subblocks),
                    leftModes,
                    picture.TopCoefficients.AsSpan(column * Coefficients, Coefficients),
                    leftCoefficients,
                    subblockModes),
                new(above, left, diagonal),
                new(picture.TopVectors.AsSpan(column * Subblocks, Subblocks), leftVectors));
            var index = first + column;
            var segment = picture.Segments.ReadIndex(ref control, index);
            var result = Vp8VideoMacroblock.Decode(ref control, ref tokens, input, work.Entropy, work.Header, work.Quantizers[segment]);
            diagonal = above;
            left = result.Motion;
            picture.TopBlocks[column] = left;
            picture.FilterLevels[index] = FilterLevel(picture, segment, result);
        }
    }

    /// <summary>Packs the resolved strength and the internal-edge flag for a macroblock.</summary>
    /// <param name="picture">The current decoder's retained workspace.</param>
    /// <param name="segment">The macroblock's segment index.</param>
    /// <param name="result">The decoded macroblock mode and filter flags.</param>
    /// <returns>The packed loop-filter level and flags.</returns>
    private static byte FilterLevel(Vp8VideoPicture picture, int segment, in Vp8MacroblockResult result)
    {
        var filter = picture.Filter;
        var level = filter.Resolve(picture.Segments.Filter(segment, filter.Level), result.Motion.Reference, result.FilterMode);
        return (byte)(level | (result.FilterInside ? Vp8VideoFilter.FilterInside : 0));
    }
}
