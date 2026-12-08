// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures lossless AVIF encoding into a reusable output writer.</summary>
public class AvifEncoderBenchmarks
{
    /// <summary>The offset of alpha in the packed input.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The reserved output capacity for the largest supported file.</summary>
    private const int OutputCapacity = AvifStillContainer.HeaderCapacity + Av1StillHeaderWriter.TileStart + Av1PaletteWriter.MaximumTileBytes;

    /// <summary>The reused output buffer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new(OutputCapacity);

    /// <summary>The current square dimensions.</summary>
    private ImageSize _size;

    /// <summary>The uniform input raster.</summary>
    private byte[] _uniform = [];

    /// <summary>The alternating black and white input raster.</summary>
    private byte[] _pattern = [];

    /// <summary>The nonuniform eight-color input raster.</summary>
    private byte[] _palette = [];

    /// <summary>The encoded eight-color file used for decode measurement.</summary>
    private ReadOnlyMemory<byte> _encoded;

    /// <summary>The reusable decoded pixels.</summary>
    private byte[] _decoded = [];

    /// <summary>Gets or sets the square width in pixels.</summary>
    [Params(Av1StillHeaderWriter.MinimumLevelDimension, Av1Palette.MaximumBlock)]
    public int Width { get; set; }

    /// <summary>Creates uniform, binary and eight-color images outside the measured region.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width);
        _uniform = new byte[_size.RedGreenBlueAlphaByteCount];
        _uniform.AsSpan().Fill(byte.MaxValue);
        _pattern = new byte[_size.RedGreenBlueAlphaByteCount];
        _palette = new byte[_size.RedGreenBlueAlphaByteCount];
        _decoded = new byte[_size.RedGreenBlueAlphaByteCount];
        const int Seed = 0x415631;
        const int ColorStep = byte.MaxValue / (Av1Palette.MaximumColors - 1);
        var random = new SeededRandom(Seed);
        random.NextBytes(_palette);
        for (var row = 0; row < Width; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var offset = ((row * Width) + column) * ImageSize.PixelBytes;
                _pattern.AsSpan(offset, Alpha).Fill(((row + column) & 1) == 0 ? (byte)0 : byte.MaxValue);
                _pattern[offset + Alpha] = byte.MaxValue;
                var luma = (byte)((_palette[offset] & (Av1Palette.MaximumColors - 1)) * ColorStep);
                _palette.AsSpan(offset, Alpha).Fill(luma);
                _palette[offset + Alpha] = byte.MaxValue;
            }
        }

        _writer.ResetWrittenCount();
        AvifEncoder.Encode(_palette, _size, _writer, CancellationToken.None);
        _encoded = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Encodes a uniform monochrome image.</summary>
    /// <returns>The length of the encoded AVIF file.</returns>
    [Benchmark]
    public int EncodeUniform()
    {
        _writer.ResetWrittenCount();
        AvifEncoder.Encode(_uniform, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Encodes a two-colour pattern requiring the full palette path.</summary>
    /// <returns>The length of the encoded AVIF file.</returns>
    [Benchmark]
    public int EncodePattern()
    {
        _writer.ResetWrittenCount();
        AvifEncoder.Encode(_pattern, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Encodes varied palette indices with the multi-symbol arithmetic path.</summary>
    /// <returns>The length of the encoded file.</returns>
    [Benchmark]
    public int EncodePalette()
    {
        _writer.ResetWrittenCount();
        ImageEncoders.Encode(ImageFileFormat.Avif, _palette, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Decodes varied palette indices to the reused RGBA output.</summary>
    /// <returns>The decoded size.</returns>
    [Benchmark]
    public ImageSize DecodePalette() => ImageDecoders.Decode(_encoded, _decoded, CancellationToken.None);
}
