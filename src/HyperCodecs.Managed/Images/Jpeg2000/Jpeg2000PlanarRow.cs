// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A reconstructed native component row borrowed during a JPEG 2000 row callback.</summary>
[DebuggerDisplay("Tile {TileIndex}, component {Component}, row {Row}")]
public readonly ref struct Jpeg2000PlanarRow
{
    /// <summary>Initializes a new instance of the <see cref="Jpeg2000PlanarRow"/> struct.</summary>
    /// <param name="tileIndex">The raster tile number.</param>
    /// <param name="component">The native component number.</param>
    /// <param name="row">The absolute row coordinate on that component's reduced grid.</param>
    /// <param name="plane">The geometry and precision of this tile-component.</param>
    /// <param name="samples">The native samples valid for the duration of the callback.</param>
    internal Jpeg2000PlanarRow(int tileIndex, int component, uint row, scoped in Jpeg2000ComponentPlane plane, ReadOnlySpan<int> samples)
    {
        TileIndex = tileIndex;
        Component = component;
        Row = row;
        Plane = plane;
        Samples = samples;
    }

    /// <summary>Gets the zero-based raster tile index.</summary>
    public int TileIndex { get; }

    /// <summary>Gets the zero-based component number in codestream order.</summary>
    public int Component { get; }

    /// <summary>Gets the absolute row coordinate on the reduced component grid.</summary>
    public uint Row { get; }

    /// <summary>Gets the tile-component geometry, sampling and precision. The sample offset is zero because no full plane is stored.</summary>
    public Jpeg2000ComponentPlane Plane { get; }

    /// <summary>Gets the native signed or unsigned samples, beginning at the plane's left edge.</summary>
    public ReadOnlySpan<int> Samples { get; }
}
