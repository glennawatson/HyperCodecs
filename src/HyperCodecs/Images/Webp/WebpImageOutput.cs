// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The framing written around one encoded VP8L image.</summary>
/// <param name="Animated">Whether to use an ANMF wrapper rather than a still RIFF form.</param>
/// <param name="X">The horizontal frame origin in units of two pixels.</param>
/// <param name="Y">The vertical frame origin in units of two pixels.</param>
/// <param name="Milliseconds">The encoded frame duration.</param>
/// <param name="Flags">The ANMF blending and disposal bits.</param>
internal readonly record struct WebpImageOutput(bool Animated, int X, int Y, int Milliseconds, byte Flags);
