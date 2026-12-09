// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures reversible wavelet encoding and MQ packet emission on smooth and dense inputs.</summary>
public class HyperCodecsJpeg2000ResolutionBenchmarks
{
    /// <summary>The width of the test raster, including the partial rightmost tile.</summary>
    private const int Width = 129;

    /// <summary>The height of the test raster, including the partial bottom tile.</summary>
    private const int Height = 95;

    /// <summary>The source image dimensions.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The deterministic image data.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The reusable compressed output.</summary>
    private readonly ArrayBufferWriter<byte> _output = new(Size.RedGreenBlueAlphaByteCount);

    /// <summary>Gets or sets the number of dyadic decompositions.</summary>
    [Params(1, 3, 6)]
    public int Levels { get; set; }

    /// <summary>Gets or sets whether the input contains dense high-frequency detail rather than smooth ramps.</summary>
    [Params(false, true)]
    public bool Noise { get; set; }

    /// <summary>Fills the input and warms the output and reusable buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        if (Noise)
        {
            const int Seed = 2000;
            new SeededRandom(Seed).NextBytes(_pixels);
        }
        else
        {
            FillRamp(_pixels);
        }

        _ = EncodeJp2();
    }

    /// <summary>Writes the lossless JP2 stream into a caller-owned writer.</summary>
    /// <returns>The written byte count.</returns>
    [Benchmark]
    public int EncodeJp2()
    {
        _output.ResetWrittenCount();
        Jpeg2000Encoder.EncodeJp2(_pixels, Size, Levels, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Creates a smooth, channel-varying ramp with opaque alpha.</summary>
    /// <param name="pixels">The destination RGBA bytes.</param>
    private static void FillRamp(Span<byte> pixels)
    {
        const int Blue = 2;
        const int Alpha = 3;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var index = ((y * Width) + x) * ImageSize.PixelBytes;
                pixels[index] = (byte)x;
                pixels[index + 1] = (byte)y;
                pixels[index + Blue] = (byte)(x + y);
                pixels[index + Alpha] = byte.MaxValue;
            }
        }
    }
}
