// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Coordinates of a VP8 prediction block within a reconstructed plane.</summary>
/// <param name="X">The first column.</param>
/// <param name="Y">The first row.</param>
/// <param name="Edge">The width and height of the block.</param>
/// <param name="Stride">The number of samples in each padded plane row.</param>
internal readonly record struct Vp8Block(int X, int Y, int Edge, int Stride);
