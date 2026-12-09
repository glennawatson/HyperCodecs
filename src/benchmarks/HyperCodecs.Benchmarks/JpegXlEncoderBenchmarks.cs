// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegXl;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures lossless JPEG XL still encoding with short and long residuals.</summary>
public class JpegXlEncoderBenchmarks
{
    /// <summary>The width and height of the benchmark image.</summary>
    private const int Side = 257;

    /// <summary>The dimensions shared by the benchmark inputs.</summary>
    private static readonly ImageSize Size = new(Side, Side);

    /// <summary>The generated original pixels.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The reusable output capacity for the least compressible case.</summary>
    private readonly ArrayBufferWriter<byte> _output = new(Size.RedGreenBlueAlphaByteCount * sizeof(ushort));

    /// <summary>Gets or sets whether the pixels are random rather than constant.</summary>
    [Params(false, true)]
    public bool Noisy { get; set; }

    /// <summary>Creates a constant or reproducibly noisy RGBA8 image without any fixture files.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 53_841;
        if (Noisy)
        {
            new SeededRandom(Seed).NextBytes(_pixels);
            return;
        }

        _pixels.AsSpan().Fill(0xA0);
    }

    /// <summary>Writes one complete lossless Modular codestream into the reused buffer.</summary>
    /// <returns>The resulting codestream size in bytes.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        JpegXlEncoder.Encode(_pixels, Size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
