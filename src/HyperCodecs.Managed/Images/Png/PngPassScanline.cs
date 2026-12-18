// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The positions covered by one decoded PNG pass scanline.</summary>
/// <param name="X">The first output column.</param>
/// <param name="Step">The distance between output columns.</param>
/// <param name="Width">The number of decoded pixels.</param>
/// <param name="Y">The output row coordinate.</param>
internal readonly record struct PngPassScanline(int X, int Step, int Width, int Y);
