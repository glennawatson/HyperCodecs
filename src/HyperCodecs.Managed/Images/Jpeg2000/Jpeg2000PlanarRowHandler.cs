// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Receives one native component row before the JPEG 2000 decoder reuses its storage.</summary>
/// <typeparam name="TState">The caller's state, which can contain spans.</typeparam>
/// <param name="row">The reconstructed samples and their native component coordinates.</param>
/// <param name="state">The caller's writable state.</param>
/// <param name="cancellationToken">The token supplied to the decoder.</param>
public delegate void Jpeg2000PlanarRowHandler<TState>(scoped Jpeg2000PlanarRow row, scoped ref TState state, CancellationToken cancellationToken)
    where TState : allows ref struct;
