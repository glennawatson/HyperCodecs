// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The fixed-point grid and vector from T.88 §7.4.5.1.</summary>
/// <param name="Size">The number of gray-scale values along each grid axis.</param>
/// <param name="X">The horizontal origin in 1/256-pixel units.</param>
/// <param name="Y">The vertical origin in 1/256-pixel units.</param>
/// <param name="StepX">The unsigned horizontal component of the vector.</param>
/// <param name="StepY">The unsigned vertical component of the vector.</param>
internal readonly record struct HalftoneGrid(ImageSize Size, int X, int Y, ushort StepX, ushort StepY)
{
    /// <summary>The number of fractional bits in the grid coordinates.</summary>
    internal const int FractionalBits = 8;

    /// <summary>Projects a row onto the region using the perpendicular vector in T.88 §6.6.5.</summary>
    /// <param name="row">The row index in grid coordinates.</param>
    /// <returns>The X and Y accumulators at the start of the row, before shifting.</returns>
    internal HalftoneGridPoint StartRow(int row) => new(X + ((long)row * StepY), Y + ((long)row * StepX));
}
