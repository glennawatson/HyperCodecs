// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The tile a quarter-turn copy works through: destination rows, a multiple of four, by destination columns.</summary>
/// <param name="Rows">The destination rows in a tile, a multiple of four.</param>
/// <param name="Columns">The destination columns in a tile, each one source row.</param>
[DebuggerDisplay("ReorientTile {Rows} × {Columns}")]
internal readonly record struct ReorientTile(int Rows, int Columns)
{
    /// <summary>The rows of the default tile: the pixels in two 64-byte cache lines.</summary>
    private const int DefaultRows = 32;

    /// <summary>The columns of the default tile.</summary>
    private const int DefaultColumns = 64;

    /// <summary>
    /// Gets the tile <c>ImageReorientLayoutBenchmarks</c> measured fastest. A tile reads two cache lines from each of 64 source rows and
    /// writes 32 destination rows of 256 bytes, 8 KB each way, which stays in the first-level cache until the tile is done.
    /// It turned 4K in 4.1 ms and 8K in 19.1 ms, against 5.1 ms and 39.8 ms untiled and 4.4 ms and 23.6 ms for 16 by 64.
    /// </summary>
    internal static ReorientTile Default => new(DefaultRows, DefaultColumns);
}
