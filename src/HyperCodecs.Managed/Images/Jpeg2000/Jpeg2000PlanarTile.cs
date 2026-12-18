// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A decoded tile whose descriptors and samples are valid only during the callback.</summary>
[DebuggerDisplay("Tile {Index}: {Layout.Size}")]
public readonly ref struct Jpeg2000PlanarTile
{
    /// <summary>Initializes a new instance of the <see cref="Jpeg2000PlanarTile"/> struct.</summary>
    /// <param name="index">The zero-based raster tile index from SOT.</param>
    /// <param name="layout">The tile's reduced reference-grid dimensions and origin.</param>
    /// <param name="planes">Tile-local component descriptors.</param>
    /// <param name="samples">The packed tile-local planes.</param>
    internal Jpeg2000PlanarTile(int index, Jpeg2000PlanarInformation layout, ReadOnlySpan<Jpeg2000ComponentPlane> planes, ReadOnlySpan<int> samples)
    {
        Index = index;
        Layout = layout;
        Planes = planes;
        Samples = samples;
    }

    /// <summary>Gets the zero-based raster tile index.</summary>
    public int Index { get; }

    /// <summary>Gets the tile bounds at the requested wavelet resolution.</summary>
    public Jpeg2000PlanarInformation Layout { get; }

    /// <summary>Gets the component descriptors in codestream order, with offsets into this tile's sample span.</summary>
    public ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; }

    /// <summary>Gets the reconstructed samples as consecutive row-major component planes.</summary>
    public ReadOnlySpan<int> Samples { get; }
}
