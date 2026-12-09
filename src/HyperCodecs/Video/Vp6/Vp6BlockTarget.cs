// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Where one 8 by 8 block lies and the vector that predicts it.</summary>
/// <param name="Plane">The plane: 0 luma, 1 Cb, 2 Cr.</param>
/// <param name="X">The column of the block's first sample.</param>
/// <param name="Y">The row of the block's first sample.</param>
/// <param name="Offset">The index of the block's first sample in the plane.</param>
/// <param name="Stride">The distance between the block's rows; twice the plane width for a field block.</param>
/// <param name="RowStep">The picture rows between the block's rows: 2 for a field block, otherwise 1.</param>
/// <param name="PlaneWidth">The plane width.</param>
/// <param name="PlaneHeight">The plane height.</param>
/// <param name="VectorX">The horizontal vector, in quarter samples for luma and eighth samples for chroma.</param>
/// <param name="VectorY">The vertical vector, in the same units.</param>
internal readonly record struct Vp6BlockTarget(
    int Plane,
    int X,
    int Y,
    int Offset,
    int Stride,
    int RowStep,
    int PlaneWidth,
    int PlaneHeight,
    int VectorX,
    int VectorY);
