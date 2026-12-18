// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Locates one subband on its native reference grid.</summary>
/// <param name="Top">The first absolute row in subband coordinates.</param>
/// <param name="Width">The width of the band.</param>
/// <param name="Height">The height of the band.</param>
/// <param name="BlockHeight">The height of a full code-block before clipping.</param>
/// <param name="Inset">The number of rows clipped from the first code-block.</param>
internal readonly record struct Jpeg2000RowBlockIndexBand(uint Top, int Width, int Height, int BlockHeight, int Inset);
