// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Webp;

/// <summary>One lossless WebP animation frame.</summary>
/// <param name="Pixels">Borrowed, packed straight-alpha RGBA8 pixels.</param>
/// <param name="Size">The frame rectangle's dimensions.</param>
/// <param name="X">The frame's even horizontal offset from the canvas origin.</param>
/// <param name="Y">The frame's even vertical offset from the canvas origin.</param>
/// <param name="Delay">The time before displaying the next frame.</param>
/// <param name="Blend">Whether to alpha-blend the rectangle rather than replacing it.</param>
/// <param name="DisposeToBackground">Whether to restore the rectangle to the background before displaying the next frame.</param>
[DebuggerDisplay("{Size} at ({X}, {Y}), {Delay}")]
public readonly record struct WebpAnimationFrame(ReadOnlyMemory<byte> Pixels, ImageSize Size, int X, int Y, TimeSpan Delay, bool Blend, bool DisposeToBackground)
{
    /// <summary>Initializes a new instance of the <see cref="WebpAnimationFrame"/> struct that replaces the full canvas.</summary>
    /// <param name="pixels">Borrowed straight-alpha RGBA8 pixels.</param>
    /// <param name="size">The canvas dimensions.</param>
    /// <param name="delay">The frame delay.</param>
    public WebpAnimationFrame(ReadOnlyMemory<byte> pixels, ImageSize size, TimeSpan delay)
        : this(pixels, size, 0, 0, delay, false, false)
    {
    }
}
