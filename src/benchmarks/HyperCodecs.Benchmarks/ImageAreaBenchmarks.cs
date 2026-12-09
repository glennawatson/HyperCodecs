// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures area reduction with preallocated buffers and clipped edges.</summary>
public class ImageAreaBenchmarks
{
    /// <summary>The irregular input dimensions.</summary>
    private const int Width = 1025;

    /// <summary>The irregular input height.</summary>
    private const int Height = 513;

    /// <summary>The packed input dimensions.</summary>
    private static readonly ImageSize SourceSize = new(Width, Height);

    /// <summary>The source reused for each reduction.</summary>
    private byte[] _pixels = [];

    /// <summary>The destination reused for each reduction.</summary>
    private byte[] _destination = [];

    /// <summary>Gets or sets the input and output pixel layout.</summary>
    [Params(ImageAreaLayout.RedGreenBlueAlpha8, ImageAreaLayout.PremultipliedBlueGreenRedAlpha8, ImageAreaLayout.Gray8, ImageAreaLayout.Coverage8)]
    public ImageAreaLayout Layout { get; set; }

    /// <summary>Gets or sets the base-two exponent of the block width.</summary>
    [Params(1, 6)]
    public int Levels { get; set; }

    /// <summary>Creates deterministic input bytes and allocates the destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var stride = Layout is ImageAreaLayout.RedGreenBlueAlpha8 or ImageAreaLayout.PremultipliedBlueGreenRedAlpha8 ? ImageSize.PixelBytes : 1;
        var reduced = ImageEdits.GetAreaReducedSize(SourceSize, Levels, Layout);
        _pixels = new byte[Width * Height * stride];
        new SeededRandom(0).NextBytes(_pixels);
        if (Layout == ImageAreaLayout.PremultipliedBlueGreenRedAlpha8)
        {
            for (var offset = 0; offset < _pixels.Length; offset += stride)
            {
                var alphaOffset = offset + stride - 1;
                var alpha = _pixels[alphaOffset];
                for (var index = offset; index < alphaOffset; index++)
                {
                    _pixels[index] = (byte)(_pixels[index] * alpha / byte.MaxValue);
                }
            }
        }

        _destination = new byte[reduced.Width * reduced.Height * stride];
        Reduce();
    }

    /// <summary>Reduces the source without allocating an output buffer.</summary>
    [Benchmark]
    public void Reduce() => ImageEdits.ReduceArea(_pixels, SourceSize, Levels, Layout, _destination, CancellationToken.None);
}
