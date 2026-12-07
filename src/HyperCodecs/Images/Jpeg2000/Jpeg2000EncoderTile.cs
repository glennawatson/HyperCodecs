// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes one clipped tile in the source raster.</summary>
/// <param name="Width">The tile width.</param>
/// <param name="Height">The tile height.</param>
/// <param name="RowBytes">The full raster row stride.</param>
internal readonly record struct Jpeg2000EncoderTile(int Width, int Height, int RowBytes);
