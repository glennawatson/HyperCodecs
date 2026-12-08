// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures managed SVG viewport clipping, paths and reference expansion.</summary>
public class SvgRendererBenchmarks
{
    /// <summary>The benchmark viewport width.</summary>
    private const int Width = 128;

    /// <summary>The benchmark viewport height.</summary>
    private const int Height = 96;

    /// <summary>A column and row within the first instance.</summary>
    private const int SampleCoordinate = 16;

    /// <summary>The output dimensions for the SVG samples.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>An SVG containing a lossless inline PNG the size of the viewport.</summary>
    private static readonly byte[] RasterArtwork = CreateRasterArtwork();

    /// <summary>A symbol referenced twice, clipping its fill and stroke to each viewport.</summary>
    private static readonly byte[] Artwork =
        """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 96">
          <symbol id="painting" viewBox="0 0 25 40" preserveAspectRatio="xMidYMid slice">
            <rect x="-4" y="-4" width="32" height="48" fill="#346a87"/>
            <path d="M0 20Q12.5-5 25 20T0 20Z" stroke="#fba" stroke-width="1.25" fill="#9bd"/>
          </symbol>
          <use href="#painting" x="4" y="8" width="40" height="32"/>
          <use href="#painting" x="54" y="32" width="56" height="40" transform="rotate(8 54 32)"/>
        </svg>
        """u8.ToArray();

    /// <summary>Overlapping silhouettes with a compound path and a nested clip.</summary>
    private static readonly byte[] ClippedArtwork =
        """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 96">
          <defs>
            <clipPath id="row"><rect x="8" y="8" width="112" height="72"/></clipPath>
            <clipPath id="panels" clip-path="url(#row)">
              <path clip-rule="evenodd" d="M8 0H64V96H8Z M24 24H40V72H24Z"/>
              <circle cx="74" cy="56" r="32" transform="translate(4 -4)"/>
            </clipPath>
          </defs>
          <rect width="128" height="96" fill="#346a87" clip-path="url(#panels)"/>
        </svg>
        """u8.ToArray();

    /// <summary>The caller-owned output retained across invocations.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>Renders reused curves and clips them at each transformed symbol viewport.</summary>
    /// <returns>One channel of the rendered artwork.</returns>
    [Benchmark]
    public byte RenderSvgSymbolInstances()
    {
        SvgRenderer.Render(Artwork, Size, _pixels, CancellationToken.None);
        return _pixels[((SampleCoordinate * Width) + SampleCoordinate) * ImageSize.PixelBytes];
    }

    /// <summary>Renders a clipped graphic with a silhouette union, a hole and an intersecting clip.</summary>
    /// <returns>One channel of the surviving artwork.</returns>
    [Benchmark]
    public byte RenderSvgClipPaths()
    {
        SvgRenderer.Render(ClippedArtwork, Size, _pixels, CancellationToken.None);
        return _pixels[((SampleCoordinate * Width) + SampleCoordinate) * ImageSize.PixelBytes];
    }

    /// <summary>Renders an embedded PNG through the normal SVG render entry point.</summary>
    /// <returns>One channel of the raster.</returns>
    [Benchmark]
    public byte RenderEmbeddedPng()
    {
        SvgRenderer.Render(RasterArtwork, Size, _pixels, CancellationToken.None);
        return _pixels[((SampleCoordinate * Width) + SampleCoordinate) * ImageSize.PixelBytes];
    }

    /// <summary>Encodes the source before benchmark measurements begin.</summary>
    /// <returns>An SVG image document with deterministic pixels.</returns>
    private static byte[] CreateRasterArtwork()
    {
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        for (var position = 0; position < pixels.Length; position += ImageSize.PixelBytes)
        {
            pixels[position] = (byte)position;
            pixels[position + 1] = (byte)(position / Width);
            pixels[position + ImageSize.PixelBytes - 1] = byte.MaxValue;
        }

        var encoded = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Svg, pixels, Size, encoded, CancellationToken.None);
        return encoded.WrittenSpan.ToArray();
    }
}
