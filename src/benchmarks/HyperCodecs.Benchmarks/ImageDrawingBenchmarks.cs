// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures drawing a premultiplied image into part of a frame with a padded row pitch.</summary>
public class ImageDrawingBenchmarks
{
    /// <summary>The frame width.</summary>
    private const int FrameWidth = 1280;

    /// <summary>The frame height.</summary>
    private const int FrameHeight = 720;

    /// <summary>The padding pixels at the end of each frame row.</summary>
    private const int FramePadding = 16;

    /// <summary>The source edge length.</summary>
    private const int SourceSide = 512;

    /// <summary>The opacity of a faded draw.</summary>
    private const byte FadedOpacity = 160;

    /// <summary>The source pixels.</summary>
    private byte[] _source = [];

    /// <summary>The frame pixels.</summary>
    private byte[] _frame = [];

    /// <summary>The source layout.</summary>
    private ImageBufferLayout _sourceLayout;

    /// <summary>The frame layout.</summary>
    private ImageBufferLayout _frameLayout;

    /// <summary>The draw options for the case.</summary>
    private ImageDrawOptions _options;

    /// <summary>Gets or sets how the drawn pixels combine with the frame.</summary>
    [Params(ImageBlendMode.Source, ImageBlendMode.SourceOver, ImageBlendMode.Plus)]
    public ImageBlendMode Blend { get; set; }

    /// <summary>Gets or sets the shape of the draw.</summary>
    [Params(ImageDrawingCase.Unscaled, ImageDrawingCase.Faded, ImageDrawingCase.NearestScaled, ImageDrawingCase.BilinearScaled)]
    public ImageDrawingCase Case { get; set; }

    /// <summary>Prepares a half-transparent source, a filled frame, and a target that runs off the frame's right edge under a clip.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 30_211;
        const int TargetX = 900;
        const int TargetY = 100;
        const int ScaledSide = 600;
        const int ClipInset = 40;
        _sourceLayout = ImageBufferLayout.Packed(new(SourceSide, SourceSide));
        _frameLayout = new(new(FrameWidth, FrameHeight), (FrameWidth + FramePadding) * ImageSize.PixelBytes);
        _source = new byte[_sourceLayout.Stride * SourceSide];
        _frame = new byte[_frameLayout.Stride * FrameHeight];
        var random = new SeededRandom(Seed);
        random.NextBytes(_source);
        random.NextBytes(_frame);
        Premultiply(_source);
        var scaled = Case is ImageDrawingCase.NearestScaled or ImageDrawingCase.BilinearScaled;
        var side = scaled ? ScaledSide : SourceSide;
        var sampling = Case == ImageDrawingCase.BilinearScaled ? ImageSampling.Bilinear : ImageSampling.Nearest;
        _options = new(ImageRectangle.Cover(_sourceLayout.Size), new(TargetX, TargetY, side, side), sampling, Blend)
        {
            Clip = new(0, ClipInset, FrameWidth, FrameHeight - ClipInset - ClipInset),
            Opacity = Case == ImageDrawingCase.Faded ? FadedOpacity : byte.MaxValue,
        };
    }

    /// <summary>Draws the source into the frame.</summary>
    /// <returns>The first byte of the frame.</returns>
    [Benchmark]
    public byte Draw()
    {
        ImageDrawing.DrawPremultiplied(_source, _sourceLayout, _frame, _frameLayout, _options, CancellationToken.None);
        return _frame[0];
    }

    /// <summary>Keeps each colour channel at or below its pixel's alpha, as premultiplied pixels are.</summary>
    /// <param name="pixels">The pixels, alpha last.</param>
    private static void Premultiply(Span<byte> pixels)
    {
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var alpha = pixels[offset + ImageSize.PixelBytes - 1];
            for (var channel = 0; channel < ImageSize.PixelBytes - 1; channel++)
            {
                pixels[offset + channel] = Math.Min(pixels[offset + channel], alpha);
            }
        }
    }
}
