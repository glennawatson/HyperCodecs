// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures turning a 1080p frame by 30 degrees with each sampler.</summary>
public class ImageTransformsBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The turn, about the frame's centre.</summary>
    private static readonly Matrix3x2 Turn = Matrix3x2.CreateRotation(MathF.PI / 6, new(960, 540));

    /// <summary>The source pixels.</summary>
    private byte[] _source = [];

    /// <summary>The destination pixels.</summary>
    private byte[] _destination = [];

    /// <summary>Gets or sets the sampler measured.</summary>
    [Params(ImageSampler.Nearest, ImageSampler.Bilinear, ImageSampler.Bicubic)]
    public ImageSampler Sampler { get; set; }

    /// <summary>Prepares the frames.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 4_051;
        _source = BenchmarkPixels.Premultiplied(Size, Seed);
        _destination = new byte[Size.RedGreenBlueAlphaByteCount];
    }

    /// <summary>Turns the frame into a destination of the same size.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Rotate()
    {
        ImageTransforms.Copy(_source, ImageBufferLayout.Packed(Size), _destination, ImageBufferLayout.Packed(Size), Turn, Sampler, CancellationToken.None);
        return _destination[0];
    }
}
