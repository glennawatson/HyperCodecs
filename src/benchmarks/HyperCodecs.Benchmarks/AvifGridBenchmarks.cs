// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures grid item assembly and clipped tile reconstruction into reused buffers.</summary>
public class AvifGridBenchmarks
{
    /// <summary>The alpha offset of each packed RGBA pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The reused container writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The visible dimensions with a short last row of tiles.</summary>
    private ImageSize _size;

    /// <summary>The opaque source with a different palette in each tile.</summary>
    private byte[] _pixels = [];

    /// <summary>The complete encoded grid.</summary>
    private ReadOnlyMemory<byte> _encoded;

    /// <summary>The reused raster output.</summary>
    private byte[] _decoded = [];

    /// <summary>Gets or sets the width, with both small and pooled reference sets.</summary>
    [Params(65, 513)]
    public int Width { get; set; }

    /// <summary>Creates a nonuniform grid with independently coded full and clipped tiles.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int TileSide = AvifGridLayout.TileSide;
        const int Colors = Av1Palette.MaximumColors;
        _size = new(Width, Width + 1);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        _decoded = new byte[_size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(0x41564946);
        random.NextBytes(_pixels);
        for (var y = 0; y < _size.Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var offset = ((y * Width) + x) * ImageSize.PixelBytes;
                var baseLuma = ((y / TileSide) + (x / TileSide)) * Colors;
                var luma = (byte)(baseLuma + (_pixels[offset] & (Colors - 1)));
                _pixels.AsSpan(offset, Alpha).Fill(luma);
                _pixels[offset + Alpha] = byte.MaxValue;
            }
        }

        _ = EncodeGrid();
        _encoded = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Encodes the complete AVIF grid into the reused writer.</summary>
    /// <returns>The encoded file length.</returns>
    [Benchmark]
    public int EncodeGrid()
    {
        _writer.ResetWrittenCount();
        ImageEncoders.Encode(ImageFileFormat.Avif, _pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Decodes and clips ordered tiles directly into the reused raster.</summary>
    /// <returns>The visible dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeGrid() => ImageDecoders.Decode(_encoded, _decoded, CancellationToken.None);
}
