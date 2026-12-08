// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures encoding repeated and literal RLE8 scanlines into a reusable buffer.</summary>
public class BmpRunLength8EncoderBenchmarks
{
    /// <summary>The odd width crosses several 255-pixel packet boundaries.</summary>
    private const int Width = 1_025;

    /// <summary>The number of scanlines in the input image.</summary>
    private const int Height = 257;

    /// <summary>Space for both headers, a two-entry palette and end-of-bitmap marker.</summary>
    private const int HeaderOverhead = 64;

    /// <summary>The black and white palette shared by both benchmark cases.</summary>
    private readonly byte[] _palette = [0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF];

    /// <summary>The packed index raster.</summary>
    private readonly byte[] _indices = new byte[Width * Height];

    /// <summary>The writer reused on each operation with room for either packet layout.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new((Width * Height * sizeof(ushort)) + (Height * sizeof(ushort)) + HeaderOverhead);

    /// <summary>Gets or sets whether the rows contain alternating indices instead of repeated colours.</summary>
    [Params(false, true)]
    public bool Alternating { get; set; }

    /// <summary>Creates either flat scanlines or a scanline-wide alternating pattern.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var y = 0; y < Height; y++)
        {
            var row = _indices.AsSpan(y * Width, Width);
            if (Alternating)
            {
                for (var x = 0; x < row.Length; x++)
                {
                    row[x] = (byte)(x & 1);
                }
            }
            else
            {
                row.Fill((byte)(y & 1));
            }
        }
    }

    /// <summary>Writes an indexed BMP including its headers, palette and all pixel commands.</summary>
    /// <returns>The file length.</returns>
    [Benchmark]
    public int EncodeRunLength8()
    {
        _writer.ResetWrittenCount();
        BmpRunLength8Encoder.Encode(_indices, new(Width, Height), _palette, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
