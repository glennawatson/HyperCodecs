// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Measures compositing six full 1080p layers, band by band in bands of different heights. A band as tall as the frame draws each
/// layer over the whole frame in turn; shorter bands keep the destination band in cache while every layer passes over it.
/// </summary>
public class ImageLayersBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The frame composited onto.</summary>
    private ImageFrame? _destination;

    /// <summary>The layers.</summary>
    private ImageLayer[] _layers = [];

    /// <summary>Gets or sets the rows in a band; 1080 is one band, which is drawing layer by layer.</summary>
    [Params(8, 34, 136, 1080)]
    public int BandRows { get; set; }

    /// <summary>Gets or sets a value indicating whether every layer uses the plain normal blend, which is bound by memory rather than arithmetic.</summary>
    [Params(true, false)]
    public bool NormalOnly { get; set; }

    /// <summary>Prepares the frames.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 5_003;
        const int LayerCount = 6;
        const float Opacity = 0.8F;
        _destination = ImageFrame.FromStraight(BenchmarkPixels.Premultiplied(Size, Seed), Size, CancellationToken.None);
        _layers = new ImageLayer[LayerCount];
        ImageLayerBlend[] blends = [ImageLayerBlend.Normal, ImageLayerBlend.Multiply, ImageLayerBlend.Screen];
        for (var index = 0; index < _layers.Length; index++)
        {
            var frame = ImageFrame.FromStraight(BenchmarkPixels.Premultiplied(Size, Seed + index + 1), Size, CancellationToken.None);
            var blend = NormalOnly ? ImageLayerBlend.Normal : blends[index % blends.Length];
            _layers[index] = new(frame, 0, 0, new(blend, ImageCompositeOperator.SourceOver, NormalOnly ? 1 : Opacity));
        }
    }

    /// <summary>Returns the pooled pixels.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _destination?.Dispose();
        foreach (var layer in _layers)
        {
            layer.Frame.Dispose();
        }
    }

    /// <summary>Composites all the layers.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte Flatten()
    {
        ImageLayers.Flatten(_destination!.Pixels, _destination.Layout, _layers, BandRows, CancellationToken.None);
        return _destination.Pixels[0];
    }
}
