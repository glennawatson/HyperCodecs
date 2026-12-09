// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures applying a combined colour adjustment to a 1080p premultiplied frame.</summary>
public class ImageColorAdjustBenchmarks
{
    /// <summary>The image width.</summary>
    private const int Width = 1920;

    /// <summary>The image height.</summary>
    private const int Height = 1080;

    /// <summary>The original pixels, restored before each pass so every pass sees the same input.</summary>
    private byte[] _original = [];

    /// <summary>The pixels adjusted in place.</summary>
    private byte[] _pixels = [];

    /// <summary>Sepia, then more contrast, then partial opacity, combined into one matrix.</summary>
    private ImageColorMatrix _matrix;

    /// <summary>Prepares random premultiplied pixels and the combined matrix.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 5_303;
        const float Sepia = 0.8F;
        const float Contrast = 1.3F;
        const float Opacity = 0.9F;
        var straight = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(straight);
        using var frame = ImageFrame.FromStraight(straight, new(Width, Height), CancellationToken.None);
        _original = frame.Pixels.ToArray();
        _pixels = new byte[_original.Length];
        _matrix = ImageColorFilters.Sepia(Sepia).Then(ImageColorFilters.Contrast(Contrast)).Then(ImageColorFilters.Opacity(Opacity));
    }

    /// <summary>Copies the original pixels back so each pass adjusts the same input.</summary>
    [IterationSetup]
    public void Restore() => _original.CopyTo(_pixels, 0);

    /// <summary>Applies the combined matrix once.</summary>
    /// <returns>The first adjusted byte, so the work is observed.</returns>
    [Benchmark]
    public byte Apply()
    {
        ImageColorAdjust.Apply(_pixels, ImageBufferLayout.Packed(new(Width, Height)), _matrix, CancellationToken.None);
        return _pixels[0];
    }
}
