// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures applying a tone curve to, and counting the histogram of, a 1080p frame.</summary>
public class ImageToneBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The curve.</summary>
    private static readonly ImageToneTable Curve = ImageTones.Curve([new(0, 0), new(64, 40), new(192, 220), new(255, 255)]);

    /// <summary>The histogram.</summary>
    private readonly ImageHistogram _histogram = new();

    /// <summary>The frame.</summary>
    private byte[] _pixels = [];

    /// <summary>Prepares the frame.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 2_909;
        _pixels = BenchmarkPixels.Premultiplied(Size, Seed);
    }

    /// <summary>Applies the curve.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Apply()
    {
        ImageTone.Apply(_pixels, ImageBufferLayout.Packed(Size), Curve, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Counts the histogram.</summary>
    /// <returns>The pixels counted, so the work is observed.</returns>
    [Benchmark]
    public long Histogram()
    {
        _histogram.Clear();
        _histogram.Count(_pixels, ImageBufferLayout.Packed(Size), CancellationToken.None);
        return _histogram.Total;
    }
}
