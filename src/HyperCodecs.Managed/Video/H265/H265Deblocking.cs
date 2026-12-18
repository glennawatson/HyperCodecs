// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Applies the deblocking filter to a decoded picture: every vertical edge first, then every horizontal edge (8.7.2).</summary>
internal static class H265Deblocking
{
    /// <summary>The grid blocks between two edges of the 8x8 filtering grid.</summary>
    private const int EdgeSpacing = 2;

    /// <summary>The samples in a grid block.</summary>
    private const int BlockSize = 4;

    /// <summary>The chroma samples between two edges that are filtered.</summary>
    private const int ChromaGrid = 8;

    /// <summary>
    /// Filters the edges of one row of coding tree blocks: its vertical edges, then its horizontal edges, including the one along its top. The edges are
    /// eight samples apart and a filter changes at most three samples either side of its edge, so no two edges of a direction touch the same sample. The
    /// vertical edges of the row above are already filtered, and the horizontal edge along the top reads the four lines above it, which no edge of the row
    /// above changes, so filtering the rows from the top down gives what filtering every vertical edge and then every horizontal edge does.
    /// </summary>
    /// <param name="context">The slice context.</param>
    /// <param name="codingTreeBlockRow">The row of coding tree blocks.</param>
    internal static void FilterRow(H265SliceContext context, int codingTreeBlockRow)
    {
        var picture = context.Picture;
        var rowBlocks = 1 << (context.Layout.CodingTreeBlockLog2 - H265Picture.GridLog2);
        var first = codingTreeBlockRow * rowBlocks;
        var end = Math.Min(first + rowBlocks, picture.GridHeight);
        for (var blockY = first; blockY < end; blockY++)
        {
            for (var blockX = EdgeSpacing; blockX < picture.GridWidth; blockX += EdgeSpacing)
            {
                FilterEdge(context, blockX, blockY, true);
            }
        }

        for (var blockY = Math.Max(first, EdgeSpacing); blockY < end; blockY += EdgeSpacing)
        {
            for (var blockX = 0; blockX < picture.GridWidth; blockX++)
            {
                FilterEdge(context, blockX, blockY, false);
            }
        }
    }

    /// <summary>Filters the segment of an edge that lies on the left or above a grid block, if it needs filtering.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="followingBlockColumn">The column of the Q block in the 4x4 grid.</param>
    /// <param name="followingBlockRow">The row of the Q block in the 4x4 grid.</param>
    /// <param name="vertical">Whether the edge is vertical.</param>
    private static void FilterEdge(H265SliceContext context, int followingBlockColumn, int followingBlockRow, bool vertical)
    {
        var picture = context.Picture;
        var followingBlockIndex = (followingBlockRow * picture.GridWidth) + followingBlockColumn;
        var precedingBlockIndex = vertical ? followingBlockIndex - 1 : followingBlockIndex - picture.GridWidth;
        var transformBit = vertical ? H265Picture.TransformEdgeLeft : H265Picture.TransformEdgeTop;
        var predictionBit = vertical ? H265Picture.PredictionEdgeLeft : H265Picture.PredictionEdgeTop;
        if ((picture.Flags[followingBlockIndex] & (transformBit | predictionBit)) == 0)
        {
            return;
        }

        var x = followingBlockColumn << H265Picture.GridLog2;
        var y = followingBlockRow << H265Picture.GridLog2;
        var followingCodingTreeBlock = CodingTreeBlockAt(context.Layout, x, y);
        var precedingCodingTreeBlock = vertical ? CodingTreeBlockAt(context.Layout, x - 1, y) : CodingTreeBlockAt(context.Layout, x, y - 1);
        var header = picture.HeaderOfCodingTreeBlock[followingCodingTreeBlock];
        if (header is null || header.Deblocking.Disabled || !CrossingAllowed(context, header, precedingCodingTreeBlock, followingCodingTreeBlock))
        {
            return;
        }

        var precedingReferences = picture.SliceReferences[picture.ReferencesIndexOfCodingTreeBlock[precedingCodingTreeBlock]];
        var followingReferences = picture.SliceReferences[picture.ReferencesIndexOfCodingTreeBlock[followingCodingTreeBlock]];
        var strength = H265BoundaryStrength.Of(picture, precedingBlockIndex, followingBlockIndex, precedingReferences, followingReferences, (picture.Flags[followingBlockIndex] & transformBit) != 0);
        if (strength == 0)
        {
            return;
        }

        var edge = new H265EdgeInformation(x, y, precedingBlockIndex, followingBlockIndex, vertical, strength);
        FilterLumaEdge(context, header, edge);
        FilterChromaEdges(context, header, edge);
    }

    /// <summary>Finds the coding tree block that holds a luma sample.</summary>
    /// <param name="layout">The picture layout.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The raster scan address.</returns>
    private static int CodingTreeBlockAt(H265PictureLayout layout, int x, int y) =>
        ((y >> layout.CodingTreeBlockLog2) * layout.WidthInCodingTreeBlocks) + (x >> layout.CodingTreeBlockLog2);

    /// <summary>Tells whether an edge between two coding tree blocks may be filtered given the slice and tile settings.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="header">The header of the slice that holds the Q block.</param>
    /// <param name="precedingCodingTreeBlock">The coding tree block holding the P side.</param>
    /// <param name="followingCodingTreeBlock">The coding tree block holding the Q side.</param>
    /// <returns><see langword="true"/> when the edge may be filtered.</returns>
    private static bool CrossingAllowed(H265SliceContext context, H265SliceHeader header, int precedingCodingTreeBlock, int followingCodingTreeBlock)
    {
        if (precedingCodingTreeBlock == followingCodingTreeBlock)
        {
            return true;
        }

        var picture = context.Picture;
        if (picture.SliceOfCodingTreeBlock[precedingCodingTreeBlock] < 0)
        {
            return false;
        }

        if (picture.SliceOfCodingTreeBlock[precedingCodingTreeBlock] != picture.SliceOfCodingTreeBlock[followingCodingTreeBlock] && !header.Deblocking.LoopFilterAcrossSlices)
        {
            return false;
        }

        return context.Layout.TileIdentifierByRasterScan[precedingCodingTreeBlock] == context.Layout.TileIdentifierByRasterScan[followingCodingTreeBlock]
            || context.PictureParameterSet.Tiles.LoopFilterAcrossTiles;
    }

    /// <summary>Filters the luma samples along an edge segment.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="header">The header of the slice that holds the Q block.</param>
    /// <param name="edge">The edge segment.</param>
    private static void FilterLumaEdge(H265SliceContext context, H265SliceHeader header, H265EdgeInformation edge)
    {
        var picture = context.Picture;
        var average = (picture.QuantiserLuma[edge.PrecedingIndex] + picture.QuantiserLuma[edge.FollowingIndex] + 1) >> 1;
        var parameters = new H265EdgeParameters(
            edge.Strength,
            average,
            header.Deblocking.ClippingThresholdOffsetDividedBy2,
            header.Deblocking.BetaOffsetDividedBy2,
            context.SequenceParameterSet.BitDepthLuma,
            (picture.Flags[edge.PrecedingIndex] & H265Picture.BypassFlag) != 0,
            (picture.Flags[edge.FollowingIndex] & H265Picture.BypassFlag) != 0);
        var stride = picture.Width;
        var segment = new H265EdgeSegment(picture.Luma, (edge.Y * stride) + edge.X, edge.Vertical ? 1 : stride, edge.Vertical ? stride : 1);
        H265EdgeFilter.FilterLuma(segment, parameters);
    }

    /// <summary>Filters the chroma samples along an edge segment when the edge lies on the chroma filtering grid.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="header">The header of the slice that holds the Q block.</param>
    /// <param name="edge">The edge segment.</param>
    private static void FilterChromaEdges(H265SliceContext context, H265SliceHeader header, H265EdgeInformation edge)
    {
        if (!context.HasChroma || edge.Strength != H265BoundaryStrength.Intra)
        {
            return;
        }

        var sequenceParameterSet = context.SequenceParameterSet;
        var chromaX = edge.X / sequenceParameterSet.SubWidthChroma;
        var chromaY = edge.Y / sequenceParameterSet.SubHeightChroma;
        if ((edge.Vertical ? chromaX : chromaY) % ChromaGrid != 0)
        {
            return;
        }

        var followingIndex = (chromaY * context.Picture.ChromaWidth) + chromaX;
        for (var component = H265Component.ChromaBlue; component <= H265Component.ChromaRed; component++)
        {
            FilterChromaPlane(context, header, edge, component, followingIndex);
        }
    }

    /// <summary>Filters the samples of one chroma component along an edge segment.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="header">The header of the slice that holds the Q block.</param>
    /// <param name="edge">The edge segment.</param>
    /// <param name="component">The chroma component, 1 or 2.</param>
    /// <param name="edgeSampleIndex">The index of the first Q sample in the chroma plane.</param>
    private static void FilterChromaPlane(H265SliceContext context, H265SliceHeader header, H265EdgeInformation edge, int component, int edgeSampleIndex)
    {
        var sequenceParameterSet = context.SequenceParameterSet;
        var picture = context.Picture;
        var average = (picture.QuantiserLuma[edge.PrecedingIndex] + picture.QuantiserLuma[edge.FollowingIndex] + 1) >> 1;
        var offset = component == H265Component.ChromaBlue ? context.PictureParameterSet.Quantization.ChromaBlueQuantiserOffset : context.PictureParameterSet.Quantization.ChromaRedQuantiserOffset;
        var parameters = new H265EdgeParameters(
            edge.Strength,
            H265Dequantizer.MapChroma(sequenceParameterSet.ChromaArrayType, average + offset),
            header.Deblocking.ClippingThresholdOffsetDividedBy2,
            header.Deblocking.BetaOffsetDividedBy2,
            sequenceParameterSet.BitDepthChroma,
            (picture.Flags[edge.PrecedingIndex] & H265Picture.BypassFlag) != 0,
            (picture.Flags[edge.FollowingIndex] & H265Picture.BypassFlag) != 0);
        var stride = picture.ChromaWidth;
        var segment = new H265EdgeSegment(picture.PlaneOf(component), edgeSampleIndex, edge.Vertical ? 1 : stride, edge.Vertical ? stride : 1);
        H265EdgeFilter.FilterChroma(segment, BlockSize / (edge.Vertical ? sequenceParameterSet.SubHeightChroma : sequenceParameterSet.SubWidthChroma), parameters);
    }
}
