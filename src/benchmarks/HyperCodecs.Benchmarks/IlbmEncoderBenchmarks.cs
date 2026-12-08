// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.IffIlbm;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures writing raw deep ILBM in a reusable output buffer.</summary>
public class IlbmEncoderBenchmarks
{
    /// <summary>The scalar-only image edge.</summary>
    private const int SmallEdge = 7;

    /// <summary>The image edge above a vector and word boundary.</summary>
    private const int LargeEdge = 513;

    /// <summary>The repeatable RGBA seed.</summary>
    private const int Seed = 0x494C424D;

    /// <summary>The encoded output, reused between operations.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The packed RGBA source.</summary>
    private byte[] _pixels = [];

    /// <summary>The raster dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the image width and height in pixels.</summary>
    [Params(SmallEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Gets or sets a value indicating whether the source contains transparent samples.</summary>
    [Params(false, true)]
    public bool Masked { get; set; }

    /// <summary>Prepares sampled RGBA and reserves the complete writer capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(_pixels);
        if (!Masked)
        {
            for (var alpha = ImageSize.PixelBytes - 1; alpha < _pixels.Length; alpha += ImageSize.PixelBytes)
            {
                _pixels[alpha] = byte.MaxValue;
            }
        }

        IlbmEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
    }

    /// <summary>Writes deep truecolor planes and a mask when needed.</summary>
    /// <returns>The FORM length in bytes, including its header.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        IlbmEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
