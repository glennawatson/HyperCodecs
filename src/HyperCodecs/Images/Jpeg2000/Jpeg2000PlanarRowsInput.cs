// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The information needed to decode one tile.</summary>
/// <param name="source">The original codestream.</param>
/// <param name="settings">The tile's effective header settings.</param>
/// <param name="plan">The tile bounds and requested resolution.</param>
/// <param name="planes">The component precision and spacing descriptors.</param>
/// <param name="tile">The raster tile number.</param>
/// <param name="requested">The components to deliver to the caller.</param>
internal readonly ref struct Jpeg2000PlanarRowsInput(
    ReadOnlySpan<byte> source,
    Jpeg2000HeaderMain settings,
    Jpeg2000TilePlan plan,
    ReadOnlySpan<Jpeg2000ComponentPlane> planes,
    int tile,
    uint requested)
{
    /// <summary>The first three components used together by the Annex G transform.</summary>
    private const uint ColorMask = (1U << Jpeg2000Header.ColorComponents) - 1;

    /// <summary>Gets or initializes the caller's sample workspace pool.</summary>
    internal ArrayPool<int>? SampleWorkspacePool { get; init; }

    /// <summary>Gets the Annex K marker scopes, or an empty scope for Part 1.</summary>
    internal Jpeg2000NonlinearityScan Nonlinearity { get; init; }

    /// <summary>Gets the original codestream bytes.</summary>
    internal ReadOnlySpan<byte> Source { get; } = source;

    /// <summary>Gets the active tile header settings.</summary>
    internal Jpeg2000HeaderMain Settings { get; } = settings;

    /// <summary>Gets the clipped tile and output geometry.</summary>
    internal Jpeg2000TilePlan Plan { get; } = plan;

    /// <summary>Gets the emitted tile-component descriptors.</summary>
    internal ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; } = planes;

    /// <summary>Gets the raster tile index.</summary>
    internal int Tile { get; } = tile;

    /// <summary>Gets the component rows to deliver without remapping their numbers.</summary>
    internal uint Requested { get; } = requested;

    /// <summary>Gets the requested outputs that depend on the tile's colour transform.</summary>
    internal uint Transformed
    {
        get
        {
            if (!Plan.Coding.Transform)
            {
                return 0;
            }

            return Requested == 0 ? ColorMask : Requested & ColorMask;
        }
    }

    /// <summary>Gets the requested components and any required colour transform inputs.</summary>
    internal uint Coded => Requested == 0 || Transformed == 0 ? Requested : Requested | ColorMask;

    /// <summary>Gets the components whose compressed samples are needed.</summary>
    internal Jpeg2000ComponentRange CodedComponents => new(Coded, 0, Plan.Components);

    /// <summary>Gets the requested components starting at the first not already emitted by the colour transform.</summary>
    /// <param name="afterColor">Whether the transformed components have already been handled.</param>
    /// <returns>The component indices in codestream order.</returns>
    internal Jpeg2000ComponentRange OutputComponents(bool afterColor) => new(Requested, afterColor ? Jpeg2000Header.ColorComponents : 0, Plan.Components);
}
