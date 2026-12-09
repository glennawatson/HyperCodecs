// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures VP8L encoding on synthetic uniform, predicted and high-entropy images.</summary>
public class WebpEncoderBenchmarks
{
    /// <summary>The width exercising a vector tail on each row.</summary>
    private const int Width = 257;

    /// <summary>The height of each input raster.</summary>
    private const int Height = 193;

    /// <summary>The offset of blue in an RGBA pixel.</summary>
    private const int Blue = 2;

    /// <summary>The offset of alpha in an RGBA pixel.</summary>
    private const int Alpha = 3;

    /// <summary>The deterministic high-entropy sample seed.</summary>
    private const int RandomSeed = 0x5650384C;

    /// <summary>The common dimensions of the benchmark inputs.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The reusable destination shared by the benchmark cases.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>A transparent raster with identical pixels.</summary>
    private readonly byte[] _uniform = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The alpha gradient with spatially predictable components.</summary>
    private readonly byte[] _gradient = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>Input with varying red, green, blue and alpha.</summary>
    private readonly byte[] _noise = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>Creates the input patterns without loading external images.</summary>
    [GlobalSetup]
    public void Setup()
    {
        new SeededRandom(RandomSeed).NextBytes(_noise);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var index = ((y * Width) + x) * ImageSize.PixelBytes;
                _gradient[index] = (byte)x;
                _gradient[index + 1] = (byte)y;
                _gradient[index + Blue] = (byte)(x + y);
                _gradient[index + Alpha] = (byte)x;
            }
        }
    }

    /// <summary>Encodes a one-color raster with singleton prefix trees.</summary>
    /// <returns>The compressed file length.</returns>
    [Benchmark]
    public int EncodeUniform() => Encode(_uniform);

    /// <summary>Encodes a gradient with compressible residuals and matches.</summary>
    /// <returns>The compressed file length.</returns>
    [Benchmark]
    public int EncodeGradient() => Encode(_gradient);

    /// <summary>Encodes high-entropy RGBA samples with few repeated pixel words.</summary>
    /// <returns>The compressed file length.</returns>
    [Benchmark]
    public int EncodeNoise() => Encode(_noise);

    /// <summary>Reuses the destination capacity while producing a fresh RIFF form.</summary>
    /// <param name="pixels">The packed input raster.</param>
    /// <returns>The compressed file length.</returns>
    private int Encode(byte[] pixels)
    {
        _writer.ResetWrittenCount();
        WebpEncoder.Encode(pixels, Size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
