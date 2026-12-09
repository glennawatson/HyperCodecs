// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures exact-size resampling of packed pixels into a reused buffer.</summary>
public class BilinearImageResizeBenchmarks
{
    /// <summary>The packed source bytes.</summary>
    private byte[] _pixels = [];

    /// <summary>The reused output bytes.</summary>
    private byte[] _destination = [];

    /// <summary>The source image dimensions.</summary>
    private ImageSize _source;

    /// <summary>The target image dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the source edge length.</summary>
    [Params(64, 257, 1024)]
    public int Side { get; set; }

    /// <summary>Gets or sets the packed sample layout.</summary>
    [Params(ImageResampleLayout.Gray8, ImageResampleLayout.RedGreenBlueUnused8, ImageResampleLayout.RedGreenBlueAlpha8)]
    public ImageResampleLayout Layout { get; set; }

    /// <summary>Prepares generated pixels and two different target ratios.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 14_709;
        const int WidthDivisor = 3;
        const int HeightDivisor = 4;
        var bytes = Layout == ImageResampleLayout.Gray8 ? 1 : ImageSize.PixelBytes;
        _source = new(Side, Side);
        _size = new(Side - (Side / WidthDivisor), Side - (Side / HeightDivisor));
        _pixels = new byte[_source.Width * _source.Height * bytes];
        new SeededRandom(Seed).NextBytes(_pixels);
        _destination = new byte[_size.Width * _size.Height * bytes];
    }

    /// <summary>Interpolates the output samples.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte Resize()
    {
        ImageEdits.ResizeBilinear(_pixels, _source, _size, Layout, _destination, CancellationToken.None);
        return _destination[0];
    }
}
