// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the optional Windows PNG path using reusable caller buffers and a synthetic image.</summary>
public class WicImageBenchmarks
{
    /// <summary>The reusable output for encoded PNG.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The top-down RGBA input for the encoder.</summary>
    private byte[] _pixels = [];

    /// <summary>The independently managed PNG input for the decoder.</summary>
    private byte[] _png = [];

    /// <summary>The reusable output for decoded RGBA.</summary>
    private byte[] _decoded = [];

    /// <summary>Gets or sets the side length of the synthetic square image.</summary>
    [Params(32, 257, 1024)]
    public int Side { get; set; }

    /// <summary>Generates a PNG with distinct channels and primes the reusable writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Blue = 2;
        const int Alpha = 3;
        var size = new ImageSize(Side, Side);
        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
        _decoded = new byte[size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < _pixels.Length; offset += sizeof(uint))
        {
            var pixelIndex = offset / sizeof(uint);
            _pixels[offset] = unchecked((byte)pixelIndex);
            _pixels[offset + 1] = unchecked((byte)(pixelIndex / Side));
            _pixels[offset + Blue] = unchecked((byte)(pixelIndex % Side));
            _pixels[offset + Alpha] = byte.MaxValue;
        }

        ImageEncoders.Encode(ImageFileFormat.Png, _pixels, size, _output, CancellationToken.None);
        _png = _output.WrittenSpan.ToArray();
        _ = EncodePng();
    }

    /// <summary>Reads the size without copying the frame pixels.</summary>
    /// <returns>The image dimensions.</returns>
    /// <exception cref="InvalidOperationException">Windows Imaging Component cannot read the PNG dimensions.</exception>
    [Benchmark]
    public ImageSize ReadSize()
    {
        var success = PlatformImageCodecs.TryGetSize(_png, out var size, out var reason, CancellationToken.None);
        return success ? size : throw new InvalidOperationException(reason);
    }

    /// <summary>Decodes the managed PNG into the reusable caller buffer.</summary>
    /// <returns>The first pixel component.</returns>
    /// <exception cref="InvalidOperationException">Windows Imaging Component cannot decode the PNG.</exception>
    [Benchmark]
    public byte DecodePng()
    {
        var success = PlatformImageCodecs.TryDecode(_png, _decoded, out _, out var reason, CancellationToken.None);
        return success ? _decoded[0] : throw new InvalidOperationException(reason);
    }

    /// <summary>Encodes the RGBA raster using the native PNG path and a reusable writer.</summary>
    /// <returns>The encoded file length.</returns>
    /// <exception cref="InvalidOperationException">Windows Imaging Component cannot encode the PNG.</exception>
    [Benchmark]
    public int EncodePng()
    {
        _output.ResetWrittenCount();
        var success = PlatformImageCodecs.TryEncode(ImageFileFormat.Png, _pixels, new(Side, Side), _output, out var reason, CancellationToken.None);
        return success ? _output.WrittenCount : throw new InvalidOperationException(reason);
    }
}
#endif
