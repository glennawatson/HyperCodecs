// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures decoding a 1080p PNG into a frame, directly and through a separate straight image, and encoding it back.</summary>
public class ImageFrameFilesBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The reused encoder output.</summary>
    private readonly FrameBufferWriter _encoded = new(0);

    /// <summary>The encoded PNG.</summary>
    private byte[] _png = [];

    /// <summary>The frame encoded.</summary>
    private ImageFrame? _frame;

    /// <summary>Prepares the PNG and the frame.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 2_731;
        _frame = ImageFrame.FromStraight(BenchmarkPixels.Premultiplied(Size, Seed), Size, CancellationToken.None);
        ImageFrameFiles.Encode(_frame, ImageFileFormat.Png, _encoded, CancellationToken.None);
        _png = _encoded.WrittenMemory.ToArray();
    }

    /// <summary>Returns the pooled arrays.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _frame?.Dispose();
        _encoded.Dispose();
    }

    /// <summary>Decodes into the frame's own pixels and premultiplies them in place.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark(Baseline = true)]
    public byte DecodeIntoFrame()
    {
        using var frame = ImageFrame.Decode(_png, CancellationToken.None);
        return frame.Pixels[0];
    }

    /// <summary>Decodes into a new straight image, then copies it into a frame.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte DecodeThroughStraightImage()
    {
        using var frame = ImageFrame.FromStraight(ImageDecoders.Load(_png, CancellationToken.None), CancellationToken.None);
        return frame.Pixels[0];
    }

    /// <summary>Encodes the frame as PNG into the reused pooled writer.</summary>
    /// <returns>The encoded length, so the work is observed.</returns>
    [Benchmark]
    public int EncodePng()
    {
        _encoded.Clear();
        ImageFrameFiles.Encode(_frame!, ImageFileFormat.Png, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }
}
