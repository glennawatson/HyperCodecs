// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Png;

/// <summary>One packed RGBA8 rectangle in a PNG animation.</summary>
/// <param name="Pixels">Borrowed, top-down pixels with straight alpha.</param>
/// <param name="Size">The rectangle dimensions.</param>
/// <param name="X">The left offset from the canvas origin.</param>
/// <param name="Y">The top offset from the canvas origin.</param>
/// <param name="Delay">The time before displaying the next frame.</param>
/// <param name="Blend">The operation used to draw this rectangle.</param>
/// <param name="Disposal">The operation applied after display.</param>
[DebuggerDisplay("{Size} at ({X}, {Y}), {Delay}")]
public readonly record struct PngAnimationRectangle(
    ReadOnlyMemory<byte> Pixels,
    ImageSize Size,
    int X,
    int Y,
    TimeSpan Delay,
    PngFrameBlend Blend,
    PngFrameDisposal Disposal);
