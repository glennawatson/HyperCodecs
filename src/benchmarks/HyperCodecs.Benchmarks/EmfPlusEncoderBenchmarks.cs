// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.EmfPlus;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures EMF+ raster output to a pre-sized, reused buffer.</summary>
public class EmfPlusEncoderBenchmarks
{
    /// <summary>The width of a small thumbnail.</summary>
    private const int ThumbnailWidth = 32;

    /// <summary>The width of a preview raster with unaligned rows.</summary>
    private const int PreviewWidth = 513;

    /// <summary>The width of a full image.</summary>
    private const int FullWidth = 1920;

    /// <summary>The width divided by the height.</summary>
    private const int AspectRatio = 2;

    /// <summary>The allowance for headers beyond the uncompressed pixel data.</summary>
    private const int HeaderAllowance = 512;

    /// <summary>The writer reused across encoding iterations.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The input RGBA pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>The dimensions for the active benchmark case.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width of the input bitmap.</summary>
    [Params(ThumbnailWidth, PreviewWidth, FullWidth)]
    public int Width { get; set; }

    /// <summary>Creates the input pixels and reserves the writing buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width / AspectRatio);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < _pixels.Length; offset++)
        {
            _pixels[offset] = unchecked((byte)offset);
        }

        _ = _writer.GetSpan(_pixels.Length + HeaderAllowance);
    }

    /// <summary>Writes one straight-alpha EMF+ metafile.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeEmfPlus()
    {
        _writer.ResetWrittenCount();
        EmfPlusEncoder.Encode(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
