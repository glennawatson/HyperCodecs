// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes the same RGBE pixels from flat and planar run-length scanlines.</summary>
public class RadianceImagesBenchmarks
{
    /// <summary>The number of pixels per scanline.</summary>
    private const int Width = 96;

    /// <summary>The number of scanlines.</summary>
    private const int Height = 64;

    /// <summary>The base red value of the colour gradient.</summary>
    private const byte BaseRed = 128;

    /// <summary>The RGBE exponent of each sample.</summary>
    private const byte Exponent = 137;

    /// <summary>The number of bytes in the three planar run packets.</summary>
    private const int RunPacketsLength = 6;

    /// <summary>The length of a scanline with one literal packet and three runs.</summary>
    private const int PlanarScanlineLength = sizeof(uint) + 1 + Width + RunPacketsLength;

    /// <summary>The encoded count for a repeated component occupying the whole scanline.</summary>
    private const byte RunPacket = 128 + Width;

    /// <summary>The blue component's offset within an encoded pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The reusable output pixel buffer.</summary>
    private readonly float[] _pixels = new float[RadianceImages.GetSampleCount(new(Width, Height))];

    /// <summary>The flat copy of the RGBE image.</summary>
    private byte[] _flat = [];

    /// <summary>The planar run-length copy of the RGBE image.</summary>
    private byte[] _planar = [];

    /// <summary>Creates equivalent images with and without planar runs.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var header = "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 64 +X 96\n"u8;
        _flat = new byte[header.Length + (Width * Height * sizeof(uint))];
        _planar = new byte[header.Length + (PlanarScanlineLength * Height)];
        header.CopyTo(_flat);
        header.CopyTo(_planar);
        for (var row = 0; row < Height; row++)
        {
            var flat = _flat.AsSpan(header.Length + (row * Width * sizeof(uint)), Width * sizeof(uint));
            var planar = _planar.AsSpan(header.Length + (row * PlanarScanlineLength), PlanarScanlineLength);
            WriteScanlines(flat, planar, (byte)row);
        }
    }

    /// <summary>Decodes packed RGBE samples without run-length encoding.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark(Baseline = true)]
    public float DecodeFlat()
    {
        _ = RadianceImages.Decode(_flat, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes component planes containing literal and run packets.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public float DecodePlanar()
    {
        _ = RadianceImages.Decode(_planar, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Writes the same gradient scanline using both encodings.</summary>
    /// <param name="flat">The output for the flat scanline.</param>
    /// <param name="planar">The output for the planar scanline.</param>
    /// <param name="green">The green component shared by every pixel in the scanline.</param>
    private static void WriteScanlines(Span<byte> flat, Span<byte> planar, byte green)
    {
        ReadOnlySpan<byte> planarHeader = [2, 2, 0, Width, Width];
        planarHeader.CopyTo(planar);
        ReadOnlySpan<byte> runs = [RunPacket, green, RunPacket, 0, RunPacket, Exponent];
        runs.CopyTo(planar[^RunPacketsLength..]);
        var redPlane = planar.Slice(planarHeader.Length, Width);
        for (var column = 0; column < Width; column++)
        {
            var red = (byte)(BaseRed + column);
            redPlane[column] = red;
            var pixel = flat.Slice(column * sizeof(uint), sizeof(uint));
            pixel[0] = red;
            pixel[1] = green;
            pixel[BlueOffset] = 0;
            pixel[^1] = Exponent;
        }
    }
}
