// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes still images into a reused output buffer.</summary>
public class HyperCodecsImageBenchmarks
{
    /// <summary>The width of the encoded test images.</summary>
    private const int Width = 257;

    /// <summary>The height of the encoded test images.</summary>
    private const int Height = 193;

    /// <summary>The common output size.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The SVG sample with overlapping shapes and an affine transform.</summary>
    private static readonly byte[] Artwork =
        """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 24">
          <path fill="#428acf" d="M3 1L29 7L16 23Z"/>
          <circle transform="translate(4 2)" cx="11" cy="9" r="5" fill="#f8ae56"/>
        </svg>
        """u8.ToArray();

    /// <summary>The reusable packed RGBA output.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The input truecolour PNG.</summary>
    private byte[] _png = [];

    /// <summary>The same truecolour PNG with the payload spread over several chunks.</summary>
    private byte[] _splitPng = [];

    /// <summary>The input baseline JPEG.</summary>
    private byte[] _jpeg = [];

    /// <summary>The input little-endian LZW TIFF.</summary>
    private byte[] _tiff = [];

    /// <summary>Loads the independently encoded image inputs.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _png = File.ReadAllBytes(Path.Combine(fixtures, "image-gradient-rgb.png"));
        _splitPng = File.ReadAllBytes(Path.Combine(fixtures, "image-gradient-split-idat.png"));
        _jpeg = File.ReadAllBytes(Path.Combine(fixtures, "image-baseline.jpg"));
        _tiff = File.ReadAllBytes(Path.Combine(fixtures, "image-lzw-le.tif"));
    }

    /// <summary>Decodes a PNG image into the reusable output.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodePng()
    {
        _ = ImageDecoders.Decode(_png, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes a PNG with multiple IDAT chunks into the reusable output.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeSplitPng()
    {
        _ = ImageDecoders.Decode(_splitPng, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes a JPEG image into the reusable output.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeJpeg()
    {
        _ = ImageDecoders.Decode(_jpeg, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes an LZW TIFF page into the reusable output.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeTiff()
    {
        _ = ImageDecoders.Decode(_tiff, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Renders the SVG artwork into the reusable output.</summary>
    /// <returns>The red sample at the centre of the output.</returns>
    [Benchmark]
    public byte RenderSvg()
    {
        SvgRenderer.Render(Artwork, Size, _pixels, CancellationToken.None);
        return _pixels[(_pixels.Length / ImageSize.PixelBytes) * sizeof(ushort)];
    }
}
