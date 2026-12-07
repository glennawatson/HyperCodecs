// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A transformed component tile in the shared coefficient workspace.</summary>
/// <param name="Bounds">The bounds on the component lattice.</param>
/// <param name="Offset">The first coefficient in the workspace.</param>
/// <param name="Quantizer">The start of its quantization table.</param>
/// <param name="Spacing">The SIZ spacing of this component in reference-grid coordinates.</param>
/// <param name="IsZero">Whether all level-shifted samples in the component tile are zero.</param>
internal readonly record struct Jpeg2000EncodeTilePacketsComponentTile(Jpeg2000Bounds Bounds, int Offset, int Quantizer, ImageSize Spacing, bool IsZero);
