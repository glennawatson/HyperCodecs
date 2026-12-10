// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Steps a piece across the cells it crosses, giving the height it has reached at each cell boundary as the exact floor of the
/// crossing, by carrying the division's remainder rather than dividing at every cell. A piece is at most one row tall and one row
/// across a cell, so every value fits an <see cref="int"/>.
/// </summary>
/// <param name="Height">The height reached at the boundary just passed, in sub-pixel steps.</param>
/// <param name="Rise">The height gained inside the cell just passed.</param>
/// <param name="Remainder">The remainder of the division that gave <paramref name="Height"/>.</param>
/// <param name="Quotient">The whole steps of height gained per cell.</param>
/// <param name="Fraction">The remainder gained per cell.</param>
/// <param name="Run">The piece's width, the divisor.</param>
[DebuggerDisplay("ShapeWalk Height {Height}, Rise {Rise}, Remainder {Remainder}, Run {Run}")]
internal readonly record struct ShapeWalk(int Height, int Rise, int Remainder, int Quotient, int Fraction, int Run)
{
    /// <summary>Starts a walk at the first cell boundary.</summary>
    /// <param name="toBoundary">The width from the piece's start to the first boundary.</param>
    /// <param name="run">The piece's width.</param>
    /// <param name="height">The piece's height.</param>
    /// <returns>The walk at the first boundary.</returns>
    internal static ShapeWalk Start(int toBoundary, int run, int height)
    {
        var reached = Math.DivRem(toBoundary * height, run, out var remainder);
        var perCell = Math.DivRem(height << ShapeEdges.StepBits, run, out var fraction);
        return new(reached, reached, remainder, perCell, fraction, run);
    }

    /// <summary>Moves a walk to the next cell boundary.</summary>
    /// <param name="walk">The walk.</param>
    /// <returns>The walk one boundary on.</returns>
    internal static ShapeWalk Next(in ShapeWalk walk)
    {
        var height = walk.Height + walk.Quotient;
        var remainder = walk.Remainder + walk.Fraction;
        if (remainder >= walk.Run)
        {
            height++;
            remainder -= walk.Run;
        }

        return walk with { Height = height, Rise = height - walk.Height, Remainder = remainder };
    }
}
