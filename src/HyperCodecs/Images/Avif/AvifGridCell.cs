// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Metadata for one ordered grid reference, indexed by item identifier during box traversal.</summary>
/// <param name="Identifier">The referenced coded item.</param>
/// <param name="Order">Its position in raster order.</param>
internal record struct AvifGridCell(uint Identifier, int Order)
{
    /// <summary>Gets or sets a value indicating whether the item is an unprotected coded AV1 image.</summary>
    internal bool Coded { get; set; }

    /// <summary>Gets or sets the extent descriptors for the coded item.</summary>
    internal AvifItemLocation Location { get; set; }

    /// <summary>Gets or sets the tile's associated spatial properties.</summary>
    internal AvifSpatialProperties Spatial { get; set; }

    /// <summary>Locates the first reference to an item in the index sorted by item identifier.</summary>
    /// <param name="cells">The sorted grid references.</param>
    /// <param name="identifier">The requested item identifier.</param>
    /// <returns>The first matching position, or -1 if absent.</returns>
    internal static int Find(ReadOnlySpan<AvifGridCell> cells, uint identifier)
    {
        var lower = 0;
        var upper = cells.Length;
        while (lower < upper)
        {
            var midpoint = lower + ((upper - lower) >> 1);
            if (cells[midpoint].Identifier < identifier)
            {
                lower = midpoint + 1;
            }
            else
            {
                upper = midpoint;
            }
        }

        return lower < cells.Length && cells[lower].Identifier == identifier ? lower : -1;
    }
}
