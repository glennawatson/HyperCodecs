// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Where a four sample segment of an edge is in a plane, and how the samples across and along the edge are spaced.</summary>
/// <param name="Plane">The plane.</param>
/// <param name="FollowingIndex">The index of the first sample on the Q side of the segment.</param>
/// <param name="Across">The distance between samples across the edge.</param>
/// <param name="Along">The distance between samples along the edge.</param>
internal readonly record struct H265EdgeSegment(ushort[] Plane, int FollowingIndex, int Across, int Along);
