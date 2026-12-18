// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>A spatial neighbour that may supply a merge candidate.</summary>
/// <param name="Available">Whether the neighbour can supply a candidate.</param>
/// <param name="Motion">The neighbour's motion, or <see cref="H265PredictionUnitMotion.None"/> when it is not available.</param>
internal readonly record struct H265MergeNeighbour(bool Available, H265PredictionUnitMotion Motion)
{
    /// <summary>Tells whether this neighbour is available and differs from two earlier neighbours.</summary>
    /// <param name="first">The first earlier neighbour to compare with.</param>
    /// <param name="second">The second earlier neighbour to compare with.</param>
    /// <returns><see langword="true"/> when the neighbour adds a candidate.</returns>
    internal bool IsNew(in H265MergeNeighbour first, in H265MergeNeighbour second) =>
        Available && !(first.Available && first.Motion == Motion) && !(second.Available && second.Motion == Motion);
}
