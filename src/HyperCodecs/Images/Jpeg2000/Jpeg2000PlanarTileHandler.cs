// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Receives one tile's native samples before the decoder reuses their storage.</summary>
/// <typeparam name="TState">The caller's state, which can contain spans.</typeparam>
/// <param name="tile">The decoded tile and its borrowed sample planes.</param>
/// <param name="state">The caller's writable state.</param>
/// <param name="cancellationToken">The token supplied to the decoder.</param>
public delegate void Jpeg2000PlanarTileHandler<TState>(scoped Jpeg2000PlanarTile tile, scoped ref TState state, CancellationToken cancellationToken)
    where TState : allows ref struct;
