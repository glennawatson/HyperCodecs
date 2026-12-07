// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The caller's stack storage for a small tile index.</summary>
/// <param name="entries">The initial tile-part entries.</param>
/// <param name="links">Extra tile-part links.</param>
/// <param name="headers">Packed packet header fragments.</param>
internal readonly ref struct Jpeg2000TileIndexScratch(Span<Jpeg2000TilePartsEntry> entries, Span<Jpeg2000TilePartsLink> links, Span<Jpeg2000PackedHeadersFragment> headers)
{
    /// <summary>Gets the initial entry storage.</summary>
    internal Span<Jpeg2000TilePartsEntry> Entries { get; } = entries;

    /// <summary>Gets the initial link storage.</summary>
    internal Span<Jpeg2000TilePartsLink> Links { get; } = links;

    /// <summary>Gets the initial packed fragment storage.</summary>
    internal Span<Jpeg2000PackedHeadersFragment> Headers { get; } = headers;

    /// <summary>Gets or initializes whether the stream may end without its trailing tile-parts or EOC.</summary>
    internal bool AllowPhysicalEnd { get; init; }
}
