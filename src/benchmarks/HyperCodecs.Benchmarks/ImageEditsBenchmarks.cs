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

    /// <summary>The output reused by the edits that write into a caller's buffer.</summary>
    private byte[] _output = [];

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
        _output = new byte[size.RedGreenBlueAlphaByteCount];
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

    /// <summary>Copies the interior rectangle into a reused buffer.</summary>
    /// <returns>The first byte written.</returns>
    [Benchmark]
    public byte CropIntoBuffer()
    {
        var image = Required.Value(_image);
        ImageEdits.Crop(image.Pixels.Span, image.Size, new(1, 1, Side - 1, Side - 1), _output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Reverses each row of pixels into a reused buffer.</summary>
    /// <returns>The first byte written.</returns>
    [Benchmark]
    public byte FlipHorizontalIntoBuffer()
    {
        var image = Required.Value(_image);
        ImageEdits.FlipHorizontal(image.Pixels.Span, image.Size, _output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Reverses the row order into a reused buffer.</summary>
    /// <returns>The first byte written.</returns>
    [Benchmark]
    public byte FlipVerticalIntoBuffer()
    {
        var image = Required.Value(_image);
        ImageEdits.FlipVertical(image.Pixels.Span, image.Size, _output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Rotates into a reused buffer.</summary>
    /// <returns>The first byte written.</returns>
    [Benchmark]
    public byte RotateClockwiseIntoBuffer()
    {
        var image = Required.Value(_image);
        ImageEdits.RotateClockwise(image.Pixels.Span, image.Size, _output, CancellationToken.None);
        return _output[0];
    }

    /// <summary>Resizes to a smaller square into a reused buffer.</summary>
    /// <returns>The first byte written.</returns>
    [Benchmark]
    public byte ResizeNearestIntoBuffer()
    {
        const int Half = 2;
        var image = Required.Value(_image);
        ImageEdits.ResizeNearest(image.Pixels.Span, image.Size, new(Side / Half, Side / Half), _output, CancellationToken.None);
        return _output[0];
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
