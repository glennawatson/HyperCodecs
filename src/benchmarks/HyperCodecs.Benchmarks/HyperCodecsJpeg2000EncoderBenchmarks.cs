// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures tiled reversible JPEG 2000 encoding with a reused caller writer.</summary>
public class HyperCodecsJpeg2000EncoderBenchmarks
{
    /// <summary>The width of the nonaligned raster.</summary>
    private const int Width = 129;

    /// <summary>The height of the nonaligned raster.</summary>
    private const int Height = 95;

    /// <summary>The encoded raster dimensions.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The packed source pixels, initialized outside measurement.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The reusable output writer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new(Size.RedGreenBlueAlphaByteCount);

    /// <summary>Gets or sets a value indicating whether to write an alpha-associated JP2 file.</summary>
    [Params(false, true)]
    public bool Jp2 { get; set; }

    /// <summary>Fills the raster and warms the writer to the maximum needed length.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 2000;
        new SeededRandom(Seed).NextBytes(_pixels);
        _ = EncodeImage();
    }

    /// <summary>Encodes a tiled J2K or JP2 image into the reusable writer.</summary>
    /// <returns>The encoded byte length.</returns>
    [Benchmark]
    public int EncodeImage()
    {
        _output.ResetWrittenCount();
        if (Jp2)
        {
            Jpeg2000Encoder.EncodeJp2(_pixels, Size, _output, CancellationToken.None);
        }
        else
        {
            Jpeg2000Encoder.EncodeCodestream(_pixels, Size, _output, CancellationToken.None);
        }

        return _output.WrittenCount;
    }
}
