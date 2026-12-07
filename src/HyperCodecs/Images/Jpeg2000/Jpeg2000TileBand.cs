// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The rectangle and coefficient precision of one band in the packed plane.</summary>
/// <param name="Left">The first column.</param>
/// <param name="Top">The first row.</param>
/// <param name="Width">The column count.</param>
/// <param name="Height">The row count.</param>
/// <param name="Kind">The subband orientation.</param>
/// <param name="Quantization">The encoded magnitude depth and reconstruction scale.</param>
/// <param name="Inset">The clipping at the first code-block on each axis.</param>
internal readonly record struct Jpeg2000TileBand(int Left, int Top, int Width, int Height, Jpeg2000Tile.BandKind Kind, Jpeg2000QuantizationParameters Quantization, ImageSize Inset);
