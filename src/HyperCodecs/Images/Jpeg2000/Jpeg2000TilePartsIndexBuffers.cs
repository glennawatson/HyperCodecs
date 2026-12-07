// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The writable tile index and initial continuation storage.</summary>
/// <param name="entries">One slot for each tile.</param>
/// <param name="links">The continuation storage before renting.</param>
internal readonly ref struct Jpeg2000TilePartsIndexBuffers(Span<Jpeg2000TilePartsEntry> entries, Span<Jpeg2000TilePartsLink> links)
{
    /// <summary>Gets one index slot per tile.</summary>
    internal Span<Jpeg2000TilePartsEntry> Entries { get; } = entries;

    /// <summary>Gets the initial storage for links to later tile-parts.</summary>
    internal Span<Jpeg2000TilePartsLink> Links { get; } = links;

    /// <summary>Gets or initializes whether a physical end without EOC may omit trailing parts.</summary>
    internal bool AllowPhysicalEnd { get; init; }
}
