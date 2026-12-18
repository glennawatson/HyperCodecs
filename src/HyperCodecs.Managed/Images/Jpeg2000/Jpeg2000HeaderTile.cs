// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The index and packet location of a tile.</summary>
/// <param name="Index">The zero-based raster tile number from SOT.</param>
/// <param name="Offset">The position after SOD.</param>
/// <param name="Length">The length of the packet data.</param>
/// <param name="Number">The tile-part's sequence number within its tile.</param>
/// <param name="DeclaredParts">The number of parts in the tile, or zero when unspecified.</param>
/// <param name="Overrides">The optional coding and quantization marker positions.</param>
internal readonly record struct Jpeg2000HeaderTile(int Index, int Offset, int Length, byte Number, byte DeclaredParts, Jpeg2000HeaderMarkerOffsets Overrides)
{
    /// <summary>Gets the position of the first PPT marker in this part, or zero if absent.</summary>
    internal int PackedPackets { get; init; }

    /// <summary>Gets whether the packet body may end before its declared length.</summary>
    internal bool Abbreviated { get; init; }
}
