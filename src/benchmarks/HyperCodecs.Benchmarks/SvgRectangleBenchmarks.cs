// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures SVG rectangles with solid paint and with transformed, clipped gradient paint.</summary>
public class SvgRectangleBenchmarks
{
    /// <summary>The output dimensions in both workloads.</summary>
    private static readonly ImageSize Size = new(512, 384);

    /// <summary>The SVG containing one opaque background rectangle.</summary>
    private static readonly byte[] Opaque = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 384">
          <rect width="512" height="384" fill="#2468ac"/>
        </svg>
        """u8.ToArray();

    /// <summary>The SVG containing a stroked gradient with an object-space clip.</summary>
    private static readonly byte[] ClippedGradient = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 384">
          <defs>
            <linearGradient id="paint"><stop stop-color="#459"/><stop offset="1" stop-color="#fba"/></linearGradient>
            <clipPath id="clip" clipPathUnits="objectBoundingBox"><rect width=".85" height="1"/></clipPath>
          </defs>
          <rect x="10.25" y="5.75" width="480" height="320" transform="skewX(4)"
                fill="url(#paint)" stroke="navy" stroke-width="1.5" clip-path="url(#clip)"/>
        </svg>
        """u8.ToArray();

    /// <summary>The reused RGBA raster.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>Fills the viewport with a solid rectangle.</summary>
    /// <returns>The first output colour channel.</returns>
    [Benchmark]
    public byte RenderOpaqueRectangle()
    {
        SvgRenderer.Render(Opaque, Size, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Renders the transformed rectangle and its stroke under a local clip.</summary>
    /// <returns>The final output colour channel.</returns>
    [Benchmark]
    public byte RenderClippedGradientRectangle()
    {
        SvgRenderer.Render(ClippedGradient, Size, _pixels, CancellationToken.None);
        return _pixels[^1];
    }
}
