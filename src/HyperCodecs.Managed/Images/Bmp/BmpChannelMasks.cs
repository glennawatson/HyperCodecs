// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Channel positions in a packed 16- or 32-bit BMP pixel.</summary>
/// <param name="Red">The red channel mask.</param>
/// <param name="Green">The green channel mask.</param>
/// <param name="Blue">The blue channel mask.</param>
/// <param name="Alpha">The alpha channel mask, or zero when the image is opaque.</param>
[DebuggerDisplay("R {Red} G {Green} B {Blue} A {Alpha}")]
public readonly record struct BmpChannelMasks(uint Red, uint Green, uint Blue, uint Alpha);
