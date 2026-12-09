// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures copying a 1080p frame upright into a reused buffer for each kind of orientation.</summary>
public class ImageReorientBenchmarks
{
    /// <summary>The frame width.</summary>
    private const int Width = 1920;

    /// <summary>The frame height.</summary>
    private const int Height = 1080;

    /// <summary>The source pixels.</summary>
    private byte[] _source = [];

    /// <summary>The destination pixels.</summary>
    private byte[] _destination = [];

    /// <summary>Gets or sets the orientation: a plain copy, a mirror, a half turn and two quarter turns.</summary>
    [Params(ExifOrientation.TopLeft, ExifOrientation.TopRight, ExifOrientation.BottomRight, ExifOrientation.RightTop, ExifOrientation.LeftBottom)]
    public ExifOrientation Orientation { get; set; }

    /// <summary>Prepares random source pixels and a destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 4_207;
        _source = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        _destination = new byte[_source.Length];
        new SeededRandom(Seed).NextBytes(_source);
    }

    /// <summary>Copies the whole frame upright.</summary>
    /// <returns>The first destination byte, so the work is observed.</returns>
    [Benchmark]
    public byte Copy()
    {
        var size = new ImageSize(Width, Height);
        ImageReorient.Copy(
            _source,
            ImageBufferLayout.Packed(size),
            new(0, 0, Width, Height),
            Orientation,
            _destination,
            ImageBufferLayout.Packed(ImageReorient.GetSize(size, Orientation)),
            CancellationToken.None);
        return _destination[0];
    }
}
