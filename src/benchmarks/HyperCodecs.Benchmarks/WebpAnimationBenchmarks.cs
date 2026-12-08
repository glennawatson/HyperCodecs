// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures lossless WebP animation output, frame replay and replacement.</summary>
public class WebpAnimationBenchmarks
{
    /// <summary>The number of encoded display frames.</summary>
    private const int Frames = 6;

    /// <summary>The caller-owned seekable stream used to measure encoding.</summary>
    private readonly MemoryStream _stream = new();

    /// <summary>The retained source WebP frames.</summary>
    private WebpAnimationFrame[] _frames = [];

    /// <summary>Receives the decoded canvas.</summary>
    private byte[] _canvas = [];

    /// <summary>The encoded frames that require replay.</summary>
    private byte[] _animation = [];

    /// <summary>The encoded animation with a final full replacement.</summary>
    private byte[] _replacement = [];

    /// <summary>The canvas dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the logical screen size on each axis.</summary>
    [Params(17, 129)]
    public int Side { get; set; }

    /// <summary>Generates the test animations and warms the reusable output stream.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Side, Side);
        _canvas = new byte[_size.RedGreenBlueAlphaByteCount];
        _frames = CreateFrames();
        _ = Encode();
        _animation = _stream.ToArray();
        var prior = _frames[^1];
        _frames[^1] = new(GeneratePixels(_size, Frames), _size, default);
        _ = Encode();
        _replacement = _stream.ToArray();
        _frames[^1] = prior;
    }

    /// <summary>Writes a lossless animation, reusing the seekable output stream.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public long Encode()
    {
        _stream.Position = 0;
        WebpAnimationEncoder.Encode(_frames, _size, 0, 0, _stream, CancellationToken.None);
        _stream.SetLength(_stream.Position);
        return _stream.Position;
    }

    /// <summary>Decodes the last frame after compositing overlapping intermediate rectangles.</summary>
    /// <returns>The canvas dimensions.</returns>
    [Benchmark]
    public ImageSize Replay() => ImageFrames.Decode(_animation, Frames - 1, _canvas, CancellationToken.None);

    /// <summary>Decodes a replacement image independently of the earlier compressed frames.</summary>
    /// <returns>The canvas dimensions.</returns>
    [Benchmark]
    public ImageSize Replace() => ImageFrames.Decode(_replacement, Frames - 1, _canvas, CancellationToken.None);

    /// <summary>Disposes the benchmark's output stream.</summary>
    [GlobalCleanup]
    public void Cleanup() => _stream.Dispose();

    /// <summary>Creates an RGBA pattern with translucent and opaque pixels.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="phase">Changes the values each frame.</param>
    /// <returns>The packed raster.</returns>
    private static byte[] GeneratePixels(ImageSize size, int phase)
    {
        const int Green = 1;
        const int Blue = 2;
        const int Alpha = ImageSize.PixelBytes - 1;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var index = offset / ImageSize.PixelBytes;
            pixels[offset] = (byte)(index + phase);
            pixels[offset + Green] = (byte)(index >> 1);
            pixels[offset + Blue] = (byte)(index * phase);
            pixels[offset + Alpha] = phase == 0 ? byte.MaxValue : (byte)(index + phase);
        }

        return pixels;
    }

    /// <summary>Creates a full still image followed by overlapping alpha rectangles.</summary>
    /// <returns>The input frames.</returns>
    private WebpAnimationFrame[] CreateFrames()
    {
        const int Offset = 2;
        var frames = new WebpAnimationFrame[Frames];
        frames[0] = new(GeneratePixels(_size, 0), _size, default);
        var patch = new ImageSize(Side >> 1, Side >> 1);
        for (var index = 1; index < frames.Length; index++)
        {
            frames[index] = new(GeneratePixels(patch, index), patch, Offset, Offset, default, true, false);
        }

        return frames;
    }
}
