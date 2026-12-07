// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>References the output image and optional cache for one entropy stream.</summary>
internal readonly ref struct WebpPixelBuffer
{
    /// <summary>Initializes a new instance of the <see cref="WebpPixelBuffer"/> struct.</summary>
    /// <param name="pixels">The packed ARGB output.</param>
    /// <param name="width">The coded width.</param>
    /// <param name="cache">The cleared color cache.</param>
    /// <param name="cacheBits">The exponent controlling cache indexing.</param>
    internal WebpPixelBuffer(Span<uint> pixels, int width, Span<uint> cache, int cacheBits)
    {
        Pixels = pixels;
        Width = width;
        Cache = cache;
        CacheBits = cacheBits;
    }

    /// <summary>Gets the packed ARGB output.</summary>
    internal Span<uint> Pixels { get; }

    /// <summary>Gets the coded width.</summary>
    internal int Width { get; }

    /// <summary>Gets the color cache.</summary>
    internal Span<uint> Cache { get; }

    /// <summary>Gets the exponent controlling cache indexing.</summary>
    internal int CacheBits { get; }
}
