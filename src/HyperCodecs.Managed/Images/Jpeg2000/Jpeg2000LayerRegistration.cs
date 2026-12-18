// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Positions the JPX codestream on its layer grid (T.801 M.11.7.7, as corrected by Corrigendum 3).</summary>
/// <param name="GridX">The denominator for horizontal scaling and offset.</param>
/// <param name="GridY">The denominator for vertical scaling and offset.</param>
/// <param name="StepX">The horizontal scale numerator.</param>
/// <param name="StepY">The vertical scale numerator.</param>
/// <param name="OffsetX">The horizontal offset numerator.</param>
/// <param name="OffsetY">The vertical offset numerator.</param>
[DebuggerDisplay("Step {StepX}/{GridX}, {StepY}/{GridY}; offset {OffsetX}, {OffsetY}")]
public readonly record struct Jpeg2000LayerRegistration(ushort GridX, ushort GridY, byte StepX, byte StepY, byte OffsetX, byte OffsetY)
{
    /// <summary>Gets whether both axes can describe a finite lattice with the origin in the registered extent.</summary>
    internal bool IsValid => StepX != 0 && StepY != 0 && OffsetX < GridX && OffsetY < GridY;

    /// <summary>Gets whether registration leaves both coordinates unchanged.</summary>
    internal bool IsIdentity => StepX == GridX && StepY == GridY && OffsetX == 0 && OffsetY == 0;
}
