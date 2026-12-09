// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures filling most of a 1080p premultiplied frame with a half-transparent colour.</summary>
public class ImageFillBenchmarks
{
    /// <summary>The frame width.</summary>
    private const int Width = 1920;

    /// <summary>The frame height.</summary>
    private const int Height = 1080;

    /// <summary>The frame pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets how the colour combines with the frame.</summary>
    [Params(ImageBlendMode.Source, ImageBlendMode.SourceOver, ImageBlendMode.Plus)]
    public ImageBlendMode Blend { get; set; }

    /// <summary>Prepares random frame pixels.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 6_101;
        _pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(_pixels);
    }

    /// <summary>Fills a 1600 by 900 rectangle that starts inside the frame.</summary>
    /// <returns>The first filled byte, so the work is observed.</returns>
    [Benchmark]
    public byte Fill()
    {
        const int Left = 100;
        const int Top = 90;
        const int AreaWidth = 1600;
        const int AreaHeight = 900;
        const byte Red = 200;
        const byte Green = 40;
        const byte Blue = 90;
        const byte Alpha = 128;
        ImageFill.Fill(_pixels, ImageBufferLayout.Packed(new(Width, Height)), new(Left, Top, AreaWidth, AreaHeight), new(Red, Green, Blue, Alpha), Blend, CancellationToken.None);
        const int PixelBytes = 4;
        return _pixels[((Top * Width) + Left) * PixelBytes];
    }
}
