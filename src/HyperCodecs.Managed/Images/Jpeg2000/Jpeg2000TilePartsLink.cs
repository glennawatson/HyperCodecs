// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A byte range of one tile-part's packet stream.</summary>
/// <param name="Offset">The offset of the first packet in the codestream.</param>
/// <param name="Length">The number of packet bytes in the part.</param>
/// <param name="Next">The one-based index of the next extra link, or zero at the final part.</param>
internal readonly record struct Jpeg2000TilePartsLink(int Offset, int Length, int Next)
{
    /// <summary>Gets the first packed fragment for this tile-part when PPM is used.</summary>
    internal int Packed { get; init; }

    /// <summary>Gets the local POC length-field position, or zero when absent.</summary>
    internal int Progression { get; init; }

    /// <summary>Gets whether these packet bytes end at a physical truncation.</summary>
    internal bool Abbreviated { get; init; }
}
