// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The unshifted square to predict in a luma or chroma plane.</summary>
/// <param name="Left">The first column in samples.</param>
/// <param name="Top">The first row in samples.</param>
/// <param name="Side">The width and height in samples.</param>
internal readonly record struct H263PredictionBlock(int Left, int Top, int Side)
{
    /// <summary>Converts a macroblock grid position to its region in one plane.</summary>
    /// <param name="position">The macroblock position.</param>
    /// <param name="side">The macroblock side in the selected plane.</param>
    /// <returns>The square prediction region.</returns>
    internal static H263PredictionBlock FromMacroblock(H263MacroblockPosition position, int side) =>
        new(position.Column * side, position.Row * side, side);
}
