// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures stored-sample box reduction and exact-size downsampling on clipped rasters.</summary>
public class ImageBoxReductionBenchmarks
{
    /// <summary>The input width.</summary>
    private const int Width = 1025;

    /// <summary>The input height.</summary>
    private const int Height = 767;

    /// <summary>The same input geometry across layouts and factors.</summary>
    private static readonly ImageSize Source = new(Width, Height);

    /// <summary>The packed inputs.</summary>
    private byte[] _pixels = [];

    /// <summary>The preallocated output for the box reduction.</summary>
    private byte[] _boxed = [];

    /// <summary>The preallocated output for exact resizing.</summary>
    private byte[] _resized = [];

    /// <summary>The exact dimensions for the combined resize.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the sample layout.</summary>
    [Params(ImageResampleLayout.Gray8, ImageResampleLayout.RedGreenBlueUnused8, ImageResampleLayout.RedGreenBlueAlpha8)]
    public ImageResampleLayout Layout { get; set; }

    /// <summary>Gets or sets the side length of a complete box.</summary>
    [Params(2, 3, 33)]
    public int Factor { get; set; }

    /// <summary>Creates deterministic samples and preallocates the caller buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 103;
        var channels = Layout == ImageResampleLayout.Gray8 ? 1 : ImageSize.PixelBytes;
        var reduced = ImageEdits.GetBoxReducedSize(Source, Factor, Layout);
        _size = new(Width / Factor, Height / Factor);
        _pixels = new byte[Width * Height * channels];
        new SeededRandom(Seed).NextBytes(_pixels);
        _boxed = new byte[reduced.Width * reduced.Height * channels];
        _resized = new byte[_size.Width * _size.Height * channels];
        Reduce();
        Downsample();
    }

    /// <summary>Writes clipped boxes to a reused output.</summary>
    [Benchmark]
    public void Reduce() => ImageEdits.ReduceBox(_pixels, Source, Factor, Layout, _boxed, CancellationToken.None);

    /// <summary>Writes the box-filtered and interpolated image to a reused output.</summary>
    [Benchmark]
    public void Downsample() => ImageEdits.Downsample(_pixels, Source, _size, Layout, _resized, CancellationToken.None);
}
