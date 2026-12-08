// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Where the neighbouring samples of an intra block are read from.</summary>
/// <param name="Plane">The colour plane.</param>
/// <param name="Stride">The samples in a row of the plane.</param>
/// <param name="HorizontalSubsampling">The luma samples per plane sample across.</param>
/// <param name="VerticalSubsampling">The luma samples per plane sample down.</param>
/// <param name="CurrentX">The column of the block in luma samples.</param>
/// <param name="CurrentY">The row of the block in luma samples.</param>
/// <param name="Constrained">Whether only intra coded neighbours may be used.</param>
internal readonly record struct H265NeighbourSource(ushort[] Plane, int Stride, int HorizontalSubsampling, int VerticalSubsampling, int CurrentX, int CurrentY, bool Constrained);
