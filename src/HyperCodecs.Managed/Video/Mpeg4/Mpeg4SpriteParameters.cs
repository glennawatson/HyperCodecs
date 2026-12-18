// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The affine warp that maps each sample of a sprite picture to the reference picture (ISO/IEC 14496-2 section 7.8.4).</summary>
/// <param name="WarpPoints">The number of warping points that remain once a pure translation has been recognised.</param>
/// <param name="Accuracy">The precision of the warping vectors.</param>
/// <param name="LumaShift">The fractional bits of the luma offsets and deltas.</param>
/// <param name="ChromaShift">The fractional bits of the chroma offsets.</param>
/// <param name="LumaOffsetX">The horizontal reference position of the first luma sample.</param>
/// <param name="LumaOffsetY">The vertical reference position of the first luma sample.</param>
/// <param name="ChromaOffsetX">The horizontal reference position of the first chroma sample.</param>
/// <param name="ChromaOffsetY">The vertical reference position of the first chroma sample.</param>
/// <param name="ColumnDeltaX">The horizontal reference step to the next sample in a row.</param>
/// <param name="RowDeltaX">The horizontal reference step to the next row.</param>
/// <param name="ColumnDeltaY">The vertical reference step to the next sample in a row.</param>
/// <param name="RowDeltaY">The vertical reference step to the next row.</param>
internal readonly record struct Mpeg4SpriteParameters(
    int WarpPoints,
    int Accuracy,
    int LumaShift,
    int ChromaShift,
    int LumaOffsetX,
    int LumaOffsetY,
    int ChromaOffsetX,
    int ChromaOffsetY,
    int ColumnDeltaX,
    int RowDeltaX,
    int ColumnDeltaY,
    int RowDeltaY);
