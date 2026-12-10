// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Measures how the size of the planar block changes the cost of compositing a 1080p frame, from blocks that fit easily in the
/// first-level data cache to blocks larger than it. Each block holds eight float planes, so a block of n pixels uses 32n bytes.
/// </summary>
public class ImageCompositeLayoutBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The frame beneath.</summary>
    private byte[] _below = [];

    /// <summary>The layer.</summary>
    private byte[] _above = [];

    /// <summary>The working planes.</summary>
    private float[] _planes = [];

    /// <summary>Gets or sets the pixels in a block.</summary>
    [Params(64, 128, 256, 512, 1024, 2048)]
    public int BlockPixels { get; set; }

    /// <summary>Gets or sets the blend measured.</summary>
    [Params(ImageLayerBlend.Multiply, ImageLayerBlend.Hue)]
    public ImageLayerBlend Blend { get; set; }

    /// <summary>Prepares random premultiplied pixels and the planes.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 7_103;
        _below = BenchmarkPixels.Premultiplied(Size, Seed);
        _above = BenchmarkPixels.Premultiplied(Size, Seed + 1);
        _planes = new float[CompositeRows.Planes * BlockPixels];
    }

    /// <summary>Composites the layer row by row through blocks of the chosen size.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Draw()
    {
        var options = new ImageCompositeOptions(Blend, ImageCompositeOperator.SourceOver, 1);
        var rowBytes = ImageBufferLayout.Packed(Size).Stride;
        for (var row = 0; row < Size.Height; row++)
        {
            CompositeRows.Apply(_below.AsSpan(row * rowBytes, rowBytes), _above.AsSpan(row * rowBytes, rowBytes), options, _planes);
        }

        return _below[0];
    }
}
