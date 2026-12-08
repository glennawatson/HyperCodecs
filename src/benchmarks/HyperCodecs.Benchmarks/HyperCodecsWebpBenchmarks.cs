// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes WebP images into a reused RGBA buffer.</summary>
public class HyperCodecsWebpBenchmarks
{
    /// <summary>The width of the reference images.</summary>
    private const int Width = 257;

    /// <summary>The height of the reference images.</summary>
    private const int Height = 193;

    /// <summary>The output buffer reused across operations.</summary>
    private readonly byte[] _pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];

    /// <summary>The VP8L image with alpha.</summary>
    private byte[] _lossless = [];

    /// <summary>The VP8 image with an ALPH chunk.</summary>
    private byte[] _lossy = [];

    /// <summary>The simple VP8 image without an alpha channel.</summary>
    private byte[] _opaque = [];

    /// <summary>The unfiltered VP8 keyframe.</summary>
    private byte[] _unfiltered = [];

    /// <summary>The animated extended WebP image.</summary>
    private byte[] _animated = [];

    /// <summary>Loads the independently encoded inputs.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _lossless = File.ReadAllBytes(Path.Combine(fixtures, "image-webp-lossless.webp"));
        _lossy = File.ReadAllBytes(Path.Combine(fixtures, "image-webp-lossy.webp"));
        _opaque = File.ReadAllBytes(Path.Combine(fixtures, "image-webp-opaque.webp"));
        _animated = File.ReadAllBytes(Path.Combine(fixtures, "image-webp-animated.webp"));
        _unfiltered = File.ReadAllBytes(Path.Combine(fixtures, "image-webp-vp8-unfiltered.webp"));
    }

    /// <summary>Decodes lossless WebP with alpha.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeLossless()
    {
        _ = ImageDecoders.Decode(_lossless, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Reads the canvas size of extended lossy WebP.</summary>
    /// <returns>The canvas dimensions.</returns>
    [Benchmark]
    public ImageSize ReadExtendedLossySize() => ImageDecoders.GetSize(_lossy, CancellationToken.None);

    /// <summary>Reads the frame size of simple lossy WebP.</summary>
    /// <returns>The frame dimensions.</returns>
    [Benchmark]
    public ImageSize ReadSimpleLossySize() => ImageDecoders.GetSize(_opaque, CancellationToken.None);

    /// <summary>Reconstructs an unfiltered VP8 keyframe and converts its luma and chroma to RGBA.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeUnfilteredVp8()
    {
        _ = ImageDecoders.Decode(_unfiltered, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes the first composited frame of an animation.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeAnimated()
    {
        _ = ImageDecoders.Decode(_animated, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
