// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The vector widths and tile a reorienting copy uses.</summary>
/// <param name="Wide">Whether to use 256-bit vectors. Only true where they are accelerated.</param>
/// <param name="Narrow">Whether to use 128-bit vectors. Only true where they are accelerated.</param>
/// <param name="Tile">The tile of a quarter turn.</param>
[DebuggerDisplay("ReorientPaths wide {Wide} narrow {Narrow} {Tile}")]
internal readonly record struct ReorientPaths(bool Wide, bool Narrow, ReorientTile Tile);
