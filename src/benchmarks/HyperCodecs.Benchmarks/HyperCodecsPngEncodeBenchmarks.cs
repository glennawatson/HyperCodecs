// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Encodes generated straight-alpha RGBA8 rasters into reused output storage.</summary>
public class HyperCodecsPngEncodeBenchmarks
{
    /// <summary>The width and height of a thumbnail.</summary>
    private const int Thumbnail = 64;

    /// <summary>The width and height of an inline image.</summary>
    private const int Inline = 512;

    /// <summary>The width and height of a large raster.</summary>
    private const int Large = 1536;

    /// <summary>The destination reused after each encode.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The dimensions derived from the selected benchmark size.</summary>
    private ImageSize _size;

    /// <summary>The prepared packed pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the width and height of the generated image.</summary>
    [Params(Thumbnail, Inline, Large)]
    public int Size { get; set; }

    /// <summary>Creates an RGBA gradient with an independent alpha gradient.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Blue = 2;
        const int Alpha = 3;
        _size = new(Size, Size);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var offset = ((y * Size) + x) * ImageSize.PixelBytes;
                _pixels[offset] = (byte)x;
                _pixels[offset + 1] = (byte)y;
                _pixels[offset + Blue] = (byte)(x + y);
                _pixels[offset + Alpha] = (byte)(x ^ y);
            }
        }
    }

    /// <summary>Writes one complete PNG.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int Encode()
    {
        _destination.ResetWrittenCount();
        PngEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Writes a complete PNG with Adam7 passes.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeAdam7()
    {
        _destination.ResetWrittenCount();
        PngEncoder.Encode(_pixels, _size, interlaced: true, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
