// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures filling and stroking paths on a 1080p frame.</summary>
public class ImageShapesBenchmarks
{
    /// <summary>The frame size.</summary>
    private static readonly ImageSize Size = new(1920, 1080);

    /// <summary>A part-clear blue.</summary>
    private static readonly ImageColor Blue = new(40, 80, 220, 200);

    /// <summary>The stroke drawn.</summary>
    private static readonly ImageStroke Pen = new(6, ImageLineCap.Round, ImageLineJoin.Round);

    /// <summary>The reused stroke outline.</summary>
    private readonly ImagePath _outline = new();

    /// <summary>The frame drawn into.</summary>
    private byte[] _pixels = [];

    /// <summary>A large ellipse.</summary>
    private ImagePath _ellipse = new();

    /// <summary>A many-pointed star that crosses itself.</summary>
    private ImagePath _star = new();

    /// <summary>The points of a zigzag line.</summary>
    private Vector2[] _zigzag = [];

    /// <summary>A radial gradient.</summary>
    private ImageGradient? _radial;

    /// <summary>Prepares the frame and paths.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 4_117;
        const float CentreX = 960;
        const float CentreY = 540;
        const float RadiusX = 800;
        const float RadiusY = 450;
        const int StarPoints = 33;
        const int StarStride = 16;
        const int ZigzagPoints = 200;
        const float ZigzagStep = 9.5F;
        const float ZigzagTop = 200;
        const float ZigzagBottom = 880;
        _pixels = BenchmarkPixels.Premultiplied(Size, Seed);
        _ellipse = new ImagePath().AddEllipse(new(CentreX, CentreY), new(RadiusX, RadiusY));
        var corners = new Vector2[StarPoints];
        for (var index = 0; index < corners.Length; index++)
        {
            var angle = MathF.Tau * (index * StarStride % StarPoints) / StarPoints;
            corners[index] = new(CentreX + (RadiusY * MathF.Cos(angle)), CentreY + (RadiusY * MathF.Sin(angle)));
        }

        _star = new ImagePath().AddPolygon(corners);
        _zigzag = new Vector2[ZigzagPoints];
        for (var index = 0; index < _zigzag.Length; index++)
        {
            _zigzag[index] = new(index * ZigzagStep, (index & 1) == 0 ? ZigzagTop : ZigzagBottom);
        }

        _outline.Clear();
        _radial = ImageGradient.Radial(new(CentreX, CentreY), RadiusX, [new(0, Blue), new(1, default)], ImageGradientSpread.Pad);
    }

    /// <summary>Fills a large ellipse.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte FillEllipse()
    {
        ImageShapes.Fill(_pixels, ImageBufferLayout.Packed(Size), _ellipse, Matrix3x2.Identity, Blue, ImageFillRule.NonZero, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Fills a self-crossing star with the even-odd rule.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte FillStar()
    {
        ImageShapes.Fill(_pixels, ImageBufferLayout.Packed(Size), _star, Matrix3x2.Identity, Blue, ImageFillRule.EvenOdd, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Strokes a zigzag across the frame into a reused outline and fills it.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte StrokeZigzag()
    {
        _outline.Clear();
        ImageStrokes.Outline(_zigzag, false, Pen, _outline);
        ImageShapes.Fill(_pixels, ImageBufferLayout.Packed(Size), _outline, Matrix3x2.Identity, Blue, ImageFillRule.NonZero, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Fills a large ellipse with a radial gradient.</summary>
    /// <returns>A byte, so the work is observed.</returns>
    [Benchmark]
    public byte FillEllipseRadial()
    {
        ImageShapes.Fill(_pixels, ImageBufferLayout.Packed(Size), _ellipse, Matrix3x2.Identity, _radial!, ImageFillRule.NonZero, CancellationToken.None);
        return _pixels[0];
    }
}
