// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures flattening, trimming and fitting a 1080p frame.</summary>
public class ImageCanvasBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The box a frame is fitted into.</summary>
    private static readonly ImageSize Box = new(1280, 1280);

    /// <summary>The background.</summary>
    private static readonly ImageColor White = new(255, 255, 255, 255);

    /// <summary>The frame flattened.</summary>
    private byte[] _pixels = [];

    /// <summary>A white frame with a mark near its centre, for the border search.</summary>
    private byte[] _bordered = [];

    /// <summary>The frame fitted.</summary>
    private ImageFrame? _frame;

    /// <summary>Prepares the frames.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 6_221;
        const int MarkAt = 960;
        _pixels = BenchmarkPixels.Premultiplied(Size, Seed);
        _bordered = new byte[Size.RedGreenBlueAlphaByteCount];
        _bordered.AsSpan().Fill(byte.MaxValue);
        const int PixelBytes = 4;
        _bordered[((MarkAt >> 1) * Size.Width * PixelBytes) + (MarkAt * PixelBytes)] = 0;
        _frame = ImageFrame.Create(Size);
        _pixels.CopyTo(_frame.Pixels);
    }

    /// <summary>Returns the fitted frame's pixels.</summary>
    [GlobalCleanup]
    public void Cleanup() => _frame?.Dispose();

    /// <summary>Lays the frame over white.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Flatten()
    {
        ImageCanvas.Flatten(_pixels, ImageBufferLayout.Packed(Size), White, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Finds the content inside a white border.</summary>
    /// <returns>The content's width, so the work is observed.</returns>
    [Benchmark]
    public int FindContent() => ImageTrim.FindContent(_bordered, ImageBufferLayout.Packed(Size), White, 0, CancellationToken.None).Width;

    /// <summary>Fits the frame inside a square box with bars.</summary>
    /// <returns>The result's first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Contain()
    {
        using var fitted = ImageFitting.ToFrame(_frame!, Box, ImageFit.Contain, ImageAnchor.Center, ImageResampleKernel.Triangle, White, CancellationToken.None);
        return fitted.Pixels[0];
    }
}
