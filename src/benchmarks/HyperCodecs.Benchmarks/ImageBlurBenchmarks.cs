// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures blurring and sharpening a 1080p premultiplied frame in place. The work does not depend on the pixel values.</summary>
public class ImageBlurBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The frame pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the standard deviation, or the box reach.</summary>
    [Params(2, 8)]
    public int Deviation { get; set; }

    /// <summary>Prepares random pixels.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 5_021;
        _pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(_pixels);
    }

    /// <summary>Blurs with a Gaussian.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Gaussian()
    {
        ImageBlur.Gaussian(_pixels, ImageBufferLayout.Packed(Size), Deviation, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Blurs with a box of the same reach.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Box()
    {
        ImageBlur.Box(_pixels, ImageBufferLayout.Packed(Size), Deviation, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Sharpens with an unsharp mask of amount one.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Unsharp()
    {
        ImageSharpen.Unsharp(_pixels, ImageBufferLayout.Packed(Size), Deviation, 1, CancellationToken.None);
        return _pixels[0];
    }
}
