// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The indexed packet parts belonging to one tile.</summary>
/// <param name="First">The first packet byte range.</param>
/// <param name="Tail">The last extra link's one-based index, or zero for one part.</param>
/// <param name="Count">The actual number of parts seen for the tile.</param>
/// <param name="Declared">The part count from any nonzero TNsot, or zero when unknown.</param>
/// <param name="Overrides">The optional markers from the first tile-part.</param>
internal readonly record struct Jpeg2000TilePartsEntry(Jpeg2000TilePartsLink First, int Tail, byte Count, byte Declared, Jpeg2000HeaderMarkerOffsets Overrides)
{
    /// <summary>Gets the complete PPT chain across this tile's parts.</summary>
    internal Jpeg2000PackedHeadersChain Packed { get; init; }

    /// <summary>Gets or initializes whether packets may be missing at the physical end of the codestream.</summary>
    internal bool CanRecoverPackets { get; init; }
}
