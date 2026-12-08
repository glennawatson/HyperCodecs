// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Psd;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures raw PSD and PSB encoding with a reused destination.</summary>
public class PsdEncoderBenchmarks
{
    /// <summary>The width of a thumbnail.</summary>
    private const int ThumbnailWidth = 32;

    /// <summary>The unaligned width of a preview image.</summary>
    private const int PreviewWidth = 513;

    /// <summary>The width of a full-size image.</summary>
    private const int FullWidth = 1920;

    /// <summary>The width divided by the height.</summary>
    private const int AspectRatio = 2;

    /// <summary>The destination allowance beyond the largest raster.</summary>
    private const int HeaderAllowance = 128;

    /// <summary>Allows sixteen-bit samples and the maximum PackBits row overhead at every benchmark width.</summary>
    private const int CapacityFactor = 3;

    /// <summary>The alpha byte offset in the input pixels.</summary>
    private const int AlphaOffset = ImageSize.PixelBytes - 1;

    /// <summary>The reused output writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The dimensions for the current benchmark parameters.</summary>
    private ImageSize _size;

    /// <summary>The packed input raster.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the width of the input image.</summary>
    [Params(ThumbnailWidth, PreviewWidth, FullWidth)]
    public int Width { get; set; }

    /// <summary>Gets or sets whether the input has nonopaque pixels.</summary>
    [Params(false, true)]
    public bool Transparency { get; set; }

    /// <summary>Builds the packed input raster and reserves the maximum output size.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width / AspectRatio);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < _pixels.Length; offset += ImageSize.PixelBytes)
        {
            var sample = unchecked((byte)(offset / ImageSize.PixelBytes));
            _pixels[offset] = sample;
            _pixels[offset + 1] = (byte)(byte.MaxValue - sample);
            _pixels[offset + AlphaOffset] = Transparency ? sample : byte.MaxValue;
        }

        _ = _writer.GetSpan((_pixels.Length * CapacityFactor) + HeaderAllowance);
    }

    /// <summary>Writes a Photoshop PSD composite.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodePsd()
    {
        _writer.ResetWrittenCount();
        PsdEncoder.EncodePsd(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes a Photoshop PSB composite.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodePsb()
    {
        _writer.ResetWrittenCount();
        PsdEncoder.EncodePsb(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes a PSD composite with PackBits row compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodePsdPackBits()
    {
        _writer.ResetWrittenCount();
        PsdEncoder.EncodePsdPackBits(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes a PSB composite with PackBits row compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodePsbPackBits()
    {
        _writer.ResetWrittenCount();
        PsdEncoder.EncodePsbPackBits(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
