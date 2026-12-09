// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Encodes generated RGBA8 animation frames into reused output space.</summary>
public class HyperCodecsPngAnimationEncoderBenchmarks
{
    /// <summary>The edge length of a thumbnail frame.</summary>
    private const int Thumbnail = 64;

    /// <summary>The edge length of a larger frame.</summary>
    private const int Large = 512;

    /// <summary>The number of frames in the short animation.</summary>
    private const int Short = 2;

    /// <summary>The number of frames in the longer animation.</summary>
    private const int Long = 8;

    /// <summary>The reusable output writer.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The generated frames.</summary>
    private ImageAnimationFrame[] _frames = [];

    /// <summary>The shared frame dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width and height of each frame.</summary>
    [Params(Thumbnail, Large)]
    public int Edge { get; set; }

    /// <summary>Gets or sets the number of frames to encode.</summary>
    [Params(Short, Long)]
    public int FrameCount { get; set; }

    /// <summary>Prepares reproducible RGBA8 inputs that produce fragmented frame payloads at the larger size.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 36_017;
        const int DelayMilliseconds = 40;
        var random = new SeededRandom(Seed);
        _size = new(Edge, Edge);
        _frames = new ImageAnimationFrame[FrameCount];
        for (var index = 0; index < _frames.Length; index++)
        {
            var pixels = new byte[_size.RedGreenBlueAlphaByteCount];
            random.NextBytes(pixels);
            _frames[index] = new(pixels, TimeSpan.FromMilliseconds(DelayMilliseconds));
        }
    }

    /// <summary>Encodes a complete animation, including the separate zlib streams of its frames.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Encode()
    {
        _destination.ResetWrittenCount();
        PngAnimationEncoder.Encode(_frames, _size, 0, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Encodes a complete animation using Adam7 in every frame.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodeAdam7()
    {
        _destination.ResetWrittenCount();
        PngAnimationEncoder.Encode(_frames, _size, 0, interlaced: true, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
