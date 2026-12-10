// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures painting gradients over a whole 1080p frame.</summary>
public class ImageGradientsBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The whole frame.</summary>
    private static readonly ImageRectangle Whole = new(0, 0, 1920, 1080);

    /// <summary>The stops.</summary>
    private static readonly ImageGradientStop[] Stops =
    [
        new(0, new(255, 0, 0, 255)),
        new(0.5F, new(0, 255, 0, 128)),
        new(1, new(0, 0, 255, 255)),
    ];

    /// <summary>The frame painted.</summary>
    private byte[] _pixels = [];

    /// <summary>A diagonal linear gradient across the middle third, padded either side.</summary>
    private ImageGradient? _linear;

    /// <summary>A repeating diagonal gradient.</summary>
    private ImageGradient? _repeating;

    /// <summary>A radial gradient.</summary>
    private ImageGradient? _radial;

    /// <summary>A conic gradient.</summary>
    private ImageGradient? _conic;

    /// <summary>Prepares the frame and gradients.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 9_031;
        const float Third = 640;
        const float Band = 37;
        const float CentreX = 960;
        const float CentreY = 540;
        const float Radius = 700;
        _pixels = BenchmarkPixels.Premultiplied(Size, Seed);
        _linear = ImageGradient.Linear(new(Third, Third), new(Third + Third, Third + Third), Stops, ImageGradientSpread.Pad);
        _repeating = ImageGradient.Linear(new(0, 0), new(Band, Band), Stops, ImageGradientSpread.Repeat);
        _radial = ImageGradient.Radial(new(CentreX, CentreY), Radius, Stops, ImageGradientSpread.Reflect);
        _conic = ImageGradient.Conic(new(CentreX, CentreY), 0, Stops);
    }

    /// <summary>Paints a padded linear gradient.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte LinearPadded() => Paint(_linear!, ImageBlendMode.Source);

    /// <summary>Paints a repeating linear gradient.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte LinearRepeating() => Paint(_repeating!, ImageBlendMode.Source);

    /// <summary>Paints a reflected radial gradient.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte Radial() => Paint(_radial!, ImageBlendMode.Source);

    /// <summary>Paints a conic gradient.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte Conic() => Paint(_conic!, ImageBlendMode.Source);

    /// <summary>Lays a padded linear gradient over the frame.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte LinearOver() => Paint(_linear!, ImageBlendMode.SourceOver);

    /// <summary>Paints a gradient over the whole frame.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="blend">How it meets the frame.</param>
    /// <returns>A byte, so the work is observed.</returns>
    private byte Paint(ImageGradient gradient, ImageBlendMode blend)
    {
        ImageGradients.Fill(_pixels, ImageBufferLayout.Packed(Size), Whole, gradient, blend, CancellationToken.None);
        return _pixels[0];
    }
}
