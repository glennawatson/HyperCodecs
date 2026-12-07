// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>A possibly partial edge block within the source raster.</summary>
/// <param name="Width">The number of source samples in a row.</param>
/// <param name="Height">The number of source rows.</param>
/// <param name="Stride">The byte distance between source row starts.</param>
internal readonly record struct ImageAreaBlock(int Width, int Height, int Stride)
{
    /// <summary>Gets the number of source pixels covered.</summary>
    internal int Count => Width * Height;
}
