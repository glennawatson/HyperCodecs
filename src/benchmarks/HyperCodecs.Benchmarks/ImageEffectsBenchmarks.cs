// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures a drop shadow under a 512-pixel layer, and a vignette and a mask over a 1080p frame.</summary>
public class ImageEffectsBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The layer size.</summary>
    private static readonly ImageSize LayerSize = new(512, 512);

    /// <summary>A soft shadow below and right of the layer.</summary>
    private static readonly ImageShadow Shadow = new(12, 12, 8, new(0, 0, 0, 160));

    /// <summary>A vignette that starts halfway out.</summary>
    private static readonly ImageVignette Corners = new(0.5F, 1, 0.6F);

    /// <summary>The frame drawn onto.</summary>
    private ImageFrame? _destination;

    /// <summary>The layer casting the shadow.</summary>
    private ImageFrame? _layer;

    /// <summary>The mask.</summary>
    private ImageFrame? _mask;

    /// <summary>Prepares the frames.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 8_317;
        const int MaskSeed = 8_319;
        _destination = ImageFrame.FromStraight(BenchmarkPixels.Premultiplied(Size, Seed), Size, CancellationToken.None);
        _layer = ImageFrame.FromStraight(BenchmarkPixels.Premultiplied(LayerSize, Seed + 1), LayerSize, CancellationToken.None);
        _mask = ImageFrame.FromStraight(BenchmarkPixels.Premultiplied(Size, MaskSeed), Size, CancellationToken.None);
    }

    /// <summary>Returns the pooled pixels.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _destination?.Dispose();
        _layer?.Dispose();
        _mask?.Dispose();
    }

    /// <summary>Draws the layer's shadow.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte DropShadow()
    {
        const int At = 400;
        ImageEffects.DrawShadow(_destination!, _layer!, At, At, Shadow, CancellationToken.None);
        return _destination!.Pixels[0];
    }

    /// <summary>Darkens the frame's corners.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte Vignette()
    {
        ImageEffects.Vignette(_destination!, Corners, CancellationToken.None);
        return _destination!.Pixels[0];
    }

    /// <summary>Masks the frame.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte Mask()
    {
        ImageEffects.Mask(_destination!, _mask!, CancellationToken.None);
        return _destination!.Pixels[0];
    }
}
