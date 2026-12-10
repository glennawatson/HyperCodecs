// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures compositing a translucent 1080p layer onto a 1080p frame.</summary>
public class ImageCompositeBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>The frame beneath.</summary>
    private byte[] _below = [];

    /// <summary>The layer.</summary>
    private byte[] _above = [];

    /// <summary>Gets or sets the blend and operator measured.</summary>
    [Params("Normal", "NormalHalf", "Multiply", "SoftLight", "Hue", "SourceIn")]
    public string Case { get; set; } = "Normal";

    /// <summary>Prepares random premultiplied pixels.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 7_103;
        _below = Premultiplied(Seed);
        _above = Premultiplied(Seed + 1);
    }

    /// <summary>Composites the layer.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Draw()
    {
        var layout = ImageBufferLayout.Packed(Size);
        ImageComposite.Draw(_below, layout, _above, layout, new(0, 0, Options()), CancellationToken.None);
        return _below[0];
    }

    /// <summary>Makes random premultiplied pixels.</summary>
    /// <param name="seed">The seed.</param>
    /// <returns>The pixels.</returns>
    private static byte[] Premultiplied(int seed)
    {
        const int AlphaIndex = 3;
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        new SeededRandom(seed).NextBytes(pixels);
        for (var at = 0; at < pixels.Length; at += AlphaIndex + 1)
        {
            for (var channel = 0; channel < AlphaIndex; channel++)
            {
                pixels[at + channel] = Math.Min(pixels[at + channel], pixels[at + AlphaIndex]);
            }
        }

        return pixels;
    }

    /// <summary>Gets the options for the case.</summary>
    /// <returns>The options.</returns>
    private ImageCompositeOptions Options()
    {
        const float Half = 0.5F;
        return Case switch
        {
            "NormalHalf" => new(ImageLayerBlend.Normal, ImageCompositeOperator.SourceOver, Half),
            "Multiply" => new(ImageLayerBlend.Multiply, ImageCompositeOperator.SourceOver, 1),
            "SoftLight" => new(ImageLayerBlend.SoftLight, ImageCompositeOperator.SourceOver, 1),
            "Hue" => new(ImageLayerBlend.Hue, ImageCompositeOperator.SourceOver, 1),
            "SourceIn" => new(ImageLayerBlend.Normal, ImageCompositeOperator.SourceIn, 1),
            _ => ImageCompositeOptions.Normal,
        };
    }
}
