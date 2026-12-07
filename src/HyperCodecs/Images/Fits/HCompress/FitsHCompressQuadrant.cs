// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>A quadrant in the linear H-transform raster.</summary>
/// <param name="Offset">The index of the first coefficient.</param>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
/// <param name="Stride">The width of the full transform raster.</param>
internal readonly record struct FitsHCompressQuadrant(int Offset, int Width, int Height, int Stride)
{
    /// <summary>Gets the number of quadrants in the two-dimensional transform.</summary>
    internal const int Count = 4;
}
