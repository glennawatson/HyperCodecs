// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>A prediction block of an inter coding unit.</summary>
/// <param name="Unit">The coding unit it belongs to.</param>
/// <param name="Area">The block's position and size in luma samples.</param>
/// <param name="PartIndex">The block's index among the prediction blocks of the unit.</param>
internal readonly record struct H265PredictionUnitBlock(H265CodingUnit Unit, BlockRect Area, int PartIndex)
{
    /// <summary>Gets the width of the coding unit.</summary>
    internal int UnitSize => 1 << Unit.Log2Size;
}
