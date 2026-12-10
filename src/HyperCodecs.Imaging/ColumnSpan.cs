// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The columns a band of a quarter turn covers with whole blocks, and how many go in each tile.</summary>
/// <param name="BlockWidth">The columns covered by whole 4 by 4 blocks.</param>
/// <param name="TileColumns">The columns in a tile.</param>
[DebuggerDisplay("ColumnSpan {BlockWidth} in tiles of {TileColumns}")]
internal readonly record struct ColumnSpan(int BlockWidth, int TileColumns);
