// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Gathers the neighbouring samples of an intra predicted block (clauses 8.3.1.2, 8.3.2.2, 8.3.3 and 8.3.4 of ITU-T H.264).</summary>
internal static class H264FullIntraEdges
{
    /// <summary>Gets the order in which the bitstream codes the 4x4 blocks of a macroblock, for each block in raster order.</summary>
    private static ReadOnlySpan<byte> CodingOrder => [0x0, 0x1, 0x4, 0x5, 0x2, 0x3, 0x6, 0x7, 0x8, 0x9, 0xC, 0xD, 0xA, 0xB, 0xE, 0xF];

    /// <summary>Gathers the samples next to a block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="edge">Receives the samples and which of them are available.</param>
    /// <param name="request">The block whose neighbours are wanted.</param>
    internal static void Gather(H264FullSlice slice, H264FullEdge edge, H264FullEdgeRequest request)
    {
        var (plane, x, y, width, height, topRight) = request;
        edge.HasCorner = TryRead(slice, plane, x - 1, y - 1, out var corner);
        edge.Corner = corner;
        edge.HasTop = true;
        for (var index = 0; index < width; index++)
        {
            edge.HasTop &= TryRead(slice, plane, x + index, y - 1, out var value);
            edge.Top[index] = value;
        }

        edge.HasLeft = true;
        for (var index = 0; index < height; index++)
        {
            edge.HasLeft &= TryRead(slice, plane, x - 1, y + index, out var value);
            edge.Left[index] = value;
        }

        edge.HasTopRight = topRight > 0 && TopRightIsDecoded(x, y, width);
        for (var index = 0; index < topRight; index++)
        {
            edge.HasTopRight &= TryRead(slice, plane, x + width + index, y - 1, out var value);
            edge.Top[width + index] = value;
        }
    }

    /// <summary>Checks whether the block above and to the right of a block inside the macroblock is decoded before it.</summary>
    /// <param name="x">The column of the block.</param>
    /// <param name="y">The row of the block.</param>
    /// <param name="size">The width of the block.</param>
    /// <returns>Whether the samples can be used. Blocks in the top row look into other macroblocks, which the caller checks.</returns>
    private static bool TopRightIsDecoded(int x, int y, int size)
    {
        if (y == 0)
        {
            return true;
        }

        if (x + size >= H264FullTables.MacroblockSize)
        {
            return false;
        }

        var other = (((y - 1) >> 2) * H264FullTables.BlocksAcross) + ((x + size) >> 2);
        var own = ((y >> 2) * H264FullTables.BlocksAcross) + (x >> 2);
        return CodingOrder[other] < CodingOrder[own];
    }

    /// <summary>Reads a sample next to the current macroblock or inside it.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="x">The column relative to the macroblock.</param>
    /// <param name="y">The row relative to the macroblock.</param>
    /// <param name="value">Receives the sample.</param>
    /// <returns>Whether the sample is available for intra prediction.</returns>
    private static bool TryRead(H264FullSlice slice, int plane, int x, int y, out int value)
    {
        value = 0;
        var width = H264FullNeighbours.PlaneMacroblockWidth(slice, plane);
        var height = H264FullNeighbours.PlaneMacroblockHeight(slice, plane);
        var location = H264FullNeighbours.Locate(slice, x, y, width, height);
        if (!location.IsAvailable || (location.Address != slice.Macroblock.Address && !IsUsable(slice, location.Address)))
        {
            return false;
        }

        var geometry = H264FullNeighbours.GeometryOf(slice, plane, location.Address);
        value = slice.Frame.Plane(H264FullNeighbours.FramePlane(slice, plane))[geometry.Base + (location.Y * geometry.Step) + location.X];
        return true;
    }

    /// <summary>Checks whether a macroblock next to the current one may be predicted from.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the neighbouring macroblock.</param>
    /// <returns>Whether its samples are available for intra prediction.</returns>
    private static bool IsUsable(H264FullSlice slice, int address)
    {
        if (!slice.PictureParameterSet.ConstrainedIntraPrediction)
        {
            return true;
        }

        var kind = slice.Picture.Kind[address];
        return !kind.IsOffLimitsToIntra(slice.Macroblock.Kind);
    }
}
