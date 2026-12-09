// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Writes APNG offset frames through a reused caller-owned buffer.</summary>
public class HyperCodecsPngAnimationRectangleBenchmarks
{
    /// <summary>The number of animation frames in each case.</summary>
    private const int FrameCount = 8;

    /// <summary>The logical canvas around the frame updates.</summary>
    private static readonly ImageSize Canvas = new(257, 193);

    /// <summary>The output writer reused across invocations.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The borrowed positioned frames.</summary>
    private PngAnimationRectangle[] _frames = [];

    /// <summary>The fully populated default still image.</summary>
    private byte[] _poster = [];

    /// <summary>Gets or sets the number of pixels per edge of an update.</summary>
    [Params(17, 129)]
    public int Edge { get; set; }

    /// <summary>Gets or sets whether the animation starts after IDAT.</summary>
    [Params(false, true)]
    public bool SeparateDefault { get; set; }

    /// <summary>Gets or sets whether to write each frame in Adam7 order.</summary>
    [Params(false, true)]
    public bool Interlaced { get; set; }

    /// <summary>Sets up offset updates and warms the output buffer before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 36_017;
        const int Offset = 7;
        const int DelayMilliseconds = 40;
        var random = new SeededRandom(Seed);
        _poster = new byte[Canvas.RedGreenBlueAlphaByteCount];
        random.NextBytes(_poster);
        _frames = new PngAnimationRectangle[FrameCount];
        var tile = new ImageSize(Edge, Edge);
        var delay = TimeSpan.FromMilliseconds(DelayMilliseconds);
        for (var index = 0; index < _frames.Length; index++)
        {
            var pixels = new byte[tile.RedGreenBlueAlphaByteCount];
            random.NextBytes(pixels);
            _frames[index] = new(pixels, tile, index * Offset, Offset, delay, PngFrameBlend.Over, PngFrameDisposal.Keep);
        }

        if (!SeparateDefault)
        {
            _frames[0] = new(_poster, Canvas, 0, 0, delay, PngFrameBlend.Source, PngFrameDisposal.Keep);
        }

        _ = Encode();
    }

    /// <summary>Writes all frame controls and independent compressed streams.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int Encode()
    {
        _writer.ResetWrittenCount();
        if (SeparateDefault)
        {
            PngAnimationEncoder.EncodeWithDefaultImage(_poster, _frames, Canvas, 0, Interlaced, _writer, CancellationToken.None);
        }
        else
        {
            PngAnimationEncoder.EncodeRectangles(_frames, Canvas, 0, Interlaced, _writer, CancellationToken.None);
        }

        return _writer.WrittenCount;
    }
}
