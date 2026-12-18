// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native PNG dimension inspection, decoding and encoding. Run on macOS.</summary>
public class MacImageCodecsBenchmarks
{
    /// <summary>The buffer writer reused by the encoding benchmark.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The original pixels used as encoder input.</summary>
    private byte[] _pixels = [];

    /// <summary>The matching encoded PNG.</summary>
    private byte[] _png = [];

    /// <summary>The output storage reused by each decode.</summary>
    private byte[] _decoded = [];

    /// <summary>The selected raster dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width and height of the image in pixels.</summary>
    [Params(32, 257, 1024)]
    public int Side { get; set; }

    /// <summary>Prepares a reproducible opaque raster and its encoded reference outside the measurements.</summary>
    /// <exception cref="InvalidOperationException">Image I/O cannot encode the reference.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Side, Side);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        _decoded = new byte[_pixels.Length];
        FillRaster(_pixels);
        if (!PlatformImageCodecs.TryEncode(ImageFileFormat.Png, _pixels, _size, _writer, out var reason, CancellationToken.None))
        {
            throw new InvalidOperationException(reason);
        }

        _png = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Reads the stored dimensions without copying pixels.</summary>
    /// <returns>The dimensions reported by Image I/O.</returns>
    [Benchmark]
    public ImageSize ReadPngSize() =>
        PlatformImageCodecs.TryGetSize(_png, out var size, out _, CancellationToken.None) ? size : default;

    /// <summary>Decodes directly into reusable packed RGBA storage.</summary>
    /// <returns>Whether Image I/O decoded a frame.</returns>
    [Benchmark]
    public bool DecodePng() =>
        PlatformImageCodecs.TryDecode(_png, _decoded, out _, out _, CancellationToken.None);

    /// <summary>Encodes into a writer whose managed storage can be reused.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodePng()
    {
        _writer.Clear();
        return PlatformImageCodecs.TryEncode(ImageFileFormat.Png, _pixels, _size, _writer, out _, CancellationToken.None)
            ? _writer.WrittenCount
            : 0;
    }

    /// <summary>Creates fixed per-channel gradients and full opacity.</summary>
    /// <param name="pixels">The synthetic RGBA8 raster.</param>
    private static void FillRaster(Span<byte> pixels)
    {
        const int Red = 0;
        const int Green = 1;
        const int Blue = 2;
        const int Alpha = 3;
        const int Shift = 8;
        for (var offset = 0; offset < pixels.Length; offset += sizeof(uint))
        {
            var pixel = pixels.Slice(offset, sizeof(uint));
            pixel[Red] = (byte)(offset / sizeof(uint));
            pixel[Green] = (byte)(offset >> Shift);
            pixel[Blue] = (byte)~pixel[Red];
            pixel[Alpha] = byte.MaxValue;
        }
    }
}
