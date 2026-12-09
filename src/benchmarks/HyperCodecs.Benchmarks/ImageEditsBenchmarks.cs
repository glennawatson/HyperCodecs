// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures ordinary edits and compares scalar and vector reversal on the same packed pixels.</summary>
public class ImageEditsBenchmarks
{
    /// <summary>The source raster reused for each operation.</summary>
    private RedGreenBlueAlphaImage? _image;

    /// <summary>The source row used by both reversal kernels.</summary>
    private uint[] _row = [];

    /// <summary>The destination row reused by both kernels.</summary>
    private uint[] _destination = [];

    /// <summary>Gets or sets the length of an input side in pixels.</summary>
    [Params(32, 257, 1024)]
    public int Side { get; set; }

    /// <summary>Creates a deterministic packed raster and reusable kernel buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const uint Sample = 0xA72519C3;
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        _image = RedGreenBlueAlphaImage.CopyFrom(size, pixels, CancellationToken.None);
        _row = new uint[Side];
        _row.AsSpan().Fill(Sample);
        _destination = new uint[Side];
    }

    /// <summary>Copies the interior rectangle.</summary>
    /// <returns>The cropped pixels.</returns>
    [Benchmark]
    public RedGreenBlueAlphaImage Crop() => ImageEdits.Crop(Required.Value(_image), 1, 1, new(Side - 1, Side - 1), CancellationToken.None);

    /// <summary>Reverses each row of pixels.</summary>
    /// <returns>The reflected raster.</returns>
    [Benchmark]
    public RedGreenBlueAlphaImage FlipHorizontal() => ImageEdits.FlipHorizontal(Required.Value(_image), CancellationToken.None);

    /// <summary>Reverses the row order.</summary>
    /// <returns>The reflected raster.</returns>
    [Benchmark]
    public RedGreenBlueAlphaImage FlipVertical() => ImageEdits.FlipVertical(Required.Value(_image), CancellationToken.None);

    /// <summary>Rotates without resampling.</summary>
    /// <returns>The rotated raster.</returns>
    [Benchmark]
    public RedGreenBlueAlphaImage RotateClockwise() => ImageEdits.RotateClockwise(Required.Value(_image), CancellationToken.None);

    /// <summary>Resizes to a smaller square with nearest-neighbour sampling.</summary>
    /// <returns>The resized raster.</returns>
    [Benchmark]
    public RedGreenBlueAlphaImage ResizeNearest()
    {
        const int Half = 2;
        return ImageEdits.ResizeNearest(Required.Value(_image), new(Side / Half, Side / Half), CancellationToken.None);
    }

    /// <summary>Reverses one packed row using scalar reads and writes.</summary>
    /// <returns>The first reversed pixel.</returns>
    [Benchmark]
    public uint ReverseRowScalar()
    {
        ImageEdits.ReverseRow(_row, _destination, vectorize: false);
        return _destination[0];
    }

    /// <summary>Reverses the same packed row with the SIMD kernel.</summary>
    /// <returns>The first reversed pixel.</returns>
    [Benchmark]
    public uint ReverseRowSimd()
    {
        ImageEdits.ReverseRow(_row, _destination, vectorize: true);
        return _destination[0];
    }
}
