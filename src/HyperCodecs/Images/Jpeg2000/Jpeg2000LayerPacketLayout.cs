// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The uncluttered packet-header inputs shared by all bands of a precinct.</summary>
/// <param name="bands">The clipped subbands in packet order.</param>
/// <param name="grids">The code-block grid for each subband.</param>
/// <param name="precinct">The offsets of this precinct's persistent state.</param>
/// <param name="layer">The quality layer index.</param>
/// <param name="style">The tile's code-block style.</param>
/// <param name="keepCoefficients">Whether to keep codeword locations for reconstruction.</param>
internal readonly ref struct Jpeg2000LayerPacketLayout(
    ReadOnlySpan<Jpeg2000TileBand> bands,
    ReadOnlySpan<ImageSize> grids,
    Jpeg2000LayerStoragePrecinct precinct,
    int layer,
    Jpeg2000BlockStyle style,
    bool keepCoefficients)
{
    /// <summary>Gets the clipped bands.</summary>
    internal ReadOnlySpan<Jpeg2000TileBand> Bands { get; } = bands;

    /// <summary>Gets the code-block grids in band order.</summary>
    internal ReadOnlySpan<ImageSize> Grids { get; } = grids;

    /// <summary>Gets this precinct's persistent state locations.</summary>
    internal Jpeg2000LayerStoragePrecinct Precinct { get; } = precinct;

    /// <summary>Gets the quality layer being parsed.</summary>
    internal int Layer { get; } = layer;

    /// <summary>Gets the tile's code-block style.</summary>
    internal Jpeg2000BlockStyle Style { get; } = style;

    /// <summary>Gets whether to keep the packet's segments for reconstruction.</summary>
    internal bool KeepCoefficients { get; } = keepCoefficients;
}
