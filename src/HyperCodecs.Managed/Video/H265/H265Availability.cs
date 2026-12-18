// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H265;

/// <summary>The availability derivation process for a block in z-scan order (6.4.1).</summary>
internal static class H265Availability
{
    /// <summary>Tells whether a neighbouring luma location may be used from the current location.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="currentX">The current column in luma samples.</param>
    /// <param name="currentY">The current row in luma samples.</param>
    /// <param name="neighbourX">The neighbour's column.</param>
    /// <param name="neighbourY">The neighbour's row.</param>
    /// <returns><see langword="true"/> when the neighbour is in the picture, comes first in z-scan order, and is in the same slice and tile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsAvailable(H265SliceContext context, int currentX, int currentY, int neighbourX, int neighbourY)
    {
        var sequenceParameterSet = context.SequenceParameterSet;
        if ((uint)neighbourX >= (uint)sequenceParameterSet.Width || (uint)neighbourY >= (uint)sequenceParameterSet.Height)
        {
            return false;
        }

        var layout = context.Layout;
        var shift = layout.MinimumTransformBlockLog2;
        var neighbourOrder = layout.MinimumTransformBlockAddressZScan[((neighbourY >> shift) * layout.WidthInMinimumTransformBlocks) + (neighbourX >> shift)];
        var currentOrder = layout.MinimumTransformBlockAddressZScan[((currentY >> shift) * layout.WidthInMinimumTransformBlocks) + (currentX >> shift)];
        if (neighbourOrder > currentOrder)
        {
            return false;
        }

        var codingTreeBlockNeighbour = ((neighbourY >> layout.CodingTreeBlockLog2) * layout.WidthInCodingTreeBlocks) + (neighbourX >> layout.CodingTreeBlockLog2);
        var codingTreeBlockCurrent = ((currentY >> layout.CodingTreeBlockLog2) * layout.WidthInCodingTreeBlocks) + (currentX >> layout.CodingTreeBlockLog2);
        return context.Picture.SliceOfCodingTreeBlock[codingTreeBlockNeighbour] == context.SliceAddressRasterScan
            && layout.TileIdentifierByRasterScan[codingTreeBlockNeighbour] == layout.TileIdentifierByRasterScan[codingTreeBlockCurrent];
    }
}
