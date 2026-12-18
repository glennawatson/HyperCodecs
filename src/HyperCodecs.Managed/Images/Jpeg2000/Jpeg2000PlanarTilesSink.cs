// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Selects exactly one of the two native sample output granularities.</summary>
/// <typeparam name="TState">The caller-owned callback state.</typeparam>
/// <param name="Tiles">The full-tile consumer.</param>
/// <param name="Rows">The tile row consumer.</param>
/// <param name="ComponentMask">The requested component rows, or zero before resolving an all-component request.</param>
internal readonly record struct Jpeg2000PlanarTilesSink<TState>(Jpeg2000PlanarTileHandler<TState>? Tiles, Jpeg2000PlanarRowHandler<TState>? Rows, uint ComponentMask)
    where TState : allows ref struct
{
    /// <summary>Gets or initializes the permitted physical-end recovery for embedded rows.</summary>
    internal Jpeg2000PdfReadMode Mode { get; init; }

    /// <summary>Gets or initializes the optional pool for native sample rows.</summary>
    internal ArrayPool<int>? SamplePool { get; init; }
}
