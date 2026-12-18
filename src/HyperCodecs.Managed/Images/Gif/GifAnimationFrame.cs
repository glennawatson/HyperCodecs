// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Gif;

/// <summary>A rectangular GIF image with its delay and disposal method.</summary>
/// <param name="Pixels">The rectangle's packed, top-down RGBA8 pixels with binary alpha.</param>
/// <param name="Size">The rectangle's dimensions.</param>
/// <param name="Left">The horizontal position on the logical screen.</param>
/// <param name="Top">The vertical position on the logical screen.</param>
/// <param name="Delay">The time to display this image.</param>
/// <param name="Disposal">What replaces this rectangle before the next image.</param>
[DebuggerDisplay("{Size} at ({Left}, {Top}), {Delay}")]
public readonly record struct GifAnimationFrame(ReadOnlyMemory<byte> Pixels, ImageSize Size, int Left, int Top, TimeSpan Delay, GifDisposal Disposal)
{
    /// <summary>Initializes a new instance of the <see cref="GifAnimationFrame"/> struct for a full-screen image.</summary>
    /// <param name="pixels">The packed RGBA8 pixels.</param>
    /// <param name="size">The logical screen size.</param>
    /// <param name="delay">The frame delay.</param>
    public GifAnimationFrame(ReadOnlyMemory<byte> pixels, ImageSize size, TimeSpan delay)
        : this(pixels, size, 0, 0, delay, GifDisposal.RestoreBackground)
    {
    }
}
