// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The motion of a neighbouring partition, as the prediction of motion vectors sees it.</summary>
/// <param name="Available">Whether the partition exists and was decoded before the current one.</param>
/// <param name="Reference">The reference index, or -1 when the partition is intra coded or does not use the list.</param>
/// <param name="X">The horizontal motion vector component.</param>
/// <param name="Y">The vertical motion vector component.</param>
internal readonly record struct H264FullNeighbourMotion(bool Available, int Reference, int X, int Y)
{
    /// <summary>Gets the motion of a partition that is not available.</summary>
    internal static H264FullNeighbourMotion None => new(false, -1, 0, 0);
}
