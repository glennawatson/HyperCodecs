// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks stroke outlines by filling them.</summary>
public sealed class ImageStrokesTests
{
    /// <summary>The generated lines.</summary>
    private const int Cases = 500;

    /// <summary>The image side.</summary>
    private const int Side = 16;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The fixed line's row.</summary>
    private const float LineRow = 3;

    /// <summary>The fixed line's first column.</summary>
    private const float LineStart = 2;

    /// <summary>The fixed line's last column.</summary>
    private const float LineEnd = 9;

    /// <summary>The fixed stroke width.</summary>
    private const float Width = 2;

    /// <summary>How far from the stroke's edge a pixel centre must be to be decided: half a pixel's diagonal and the curve tolerance.</summary>
    private const float Margin = 1F;

    /// <summary>The most generated points.</summary>
    private const int MostPoints = 5;

    /// <summary>The largest generated width.</summary>
    private const float WidestStroke = 6;

    /// <summary>Half, for pixel centres.</summary>
    private const float Half = 0.5F;

    /// <summary>Opaque white.</summary>
    private static readonly ImageColor White = new(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);

    /// <summary>Gets generated polylines with their widths.</summary>
    private static Gen<StrokeCase> Lines { get; } =
        Gen.Select(Gen.Single[0, Side].Array[Gen.Int[PixelBytes, MostPoints + MostPoints]], Gen.Single[1, WidestStroke], Gen.Bool, NewCase);

    /// <summary>Checks a butt-capped horizontal line covers its pixels and stops at its ends.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Outline_ButtLine_StopsAtItsEnds(CancellationToken cancellationToken)
    {
        using var frame = Draw(new(Width, ImageLineCap.Butt, ImageLineJoin.Round), cancellationToken);
        await Assert.That(Alpha(frame, (int)LineStart, (int)LineRow)).IsEqualTo(byte.MaxValue);
        await Assert.That(Alpha(frame, (int)LineStart - 1, (int)LineRow)).IsEqualTo((byte)0);
        await Assert.That(Alpha(frame, (int)LineEnd, (int)LineRow)).IsEqualTo((byte)0);
    }

    /// <summary>Checks a square-capped line continues half its width past each end.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Outline_SquareLine_ReachesPastItsEnds(CancellationToken cancellationToken)
    {
        using var frame = Draw(new(Width, ImageLineCap.Square, ImageLineJoin.Round), cancellationToken);
        await Assert.That(Alpha(frame, (int)LineStart - 1, (int)LineRow)).IsEqualTo(byte.MaxValue);
        await Assert.That(Alpha(frame, (int)LineEnd, (int)LineRow)).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Checks a rectangle's outline leaves its middle clear.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Outline_RectanglePath_IsARing(CancellationToken cancellationToken)
    {
        const float Corner = 3;
        const float Size = 10;
        const int Middle = 8;
        const byte HalfCovered = 0x80;
        using var frame = ImageFrame.Create(new(Side, Side));
        var outline = new ImagePath();
        ImageStrokes.Outline(new ImagePath().AddRectangle(new(Corner, Corner), new(Size, Size)), new(Width, ImageLineCap.Butt, ImageLineJoin.Bevel), outline);
        ImageShapes.Fill(frame, outline, White, ImageFillRule.NonZero, cancellationToken);
        await Assert.That(Alpha(frame, (int)Corner, Middle)).IsEqualTo(byte.MaxValue);
        await Assert.That(Alpha(frame, Middle, Middle)).IsEqualTo((byte)0);
        await Assert.That(Alpha(frame, (int)Corner - 1, (int)Corner - 1)).IsEqualTo(HalfCovered).Because("a bevel cuts the outer corner pixel on its diagonal");
    }

    /// <summary>Checks a width that is not positive is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Outline_ZeroWidth_Throws() =>
        await Assert.That(static () => ImageStrokes.Outline([Vector2.Zero, Vector2.One], false, new(0, ImageLineCap.Butt, ImageLineJoin.Round), new()))
            .Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks every generated round stroke covers the pixels well inside its reach and leaves those well outside it.</summary>
    [Test]
    public void Outline_GeneratedRoundLines_CoverTheirReach() =>
        Lines.Sample(CoversReach, seed: "6tHw1Ns4bXq8", iter: Cases, threads: 1);

    /// <summary>Makes a generated case.</summary>
    /// <param name="coordinates">The points' coordinates, in pairs.</param>
    /// <param name="width">The width.</param>
    /// <param name="closed">Whether the line is closed.</param>
    /// <returns>The case.</returns>
    private static StrokeCase NewCase(float[] coordinates, float width, bool closed)
    {
        var points = new Vector2[coordinates.Length >> 1];
        for (var index = 0; index < points.Length; index++)
        {
            points[index] = new(coordinates[index + index], coordinates[index + index + 1]);
        }

        return new(points, width, closed);
    }

    /// <summary>Strokes one generated line and checks the decided pixels.</summary>
    /// <param name="line">The case.</param>
    /// <returns>Whether every decided pixel is right.</returns>
    private static bool CoversReach(StrokeCase line)
    {
        var (points, width, closed) = line;
        var outline = new ImagePath();
        ImageStrokes.Outline(points, closed, new(width, ImageLineCap.Round, ImageLineJoin.Round), outline);
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        ImageShapes.Fill(pixels, ImageBufferLayout.Packed(size), outline, Matrix3x2.Identity, White, ImageFillRule.NonZero, CancellationToken.None);
        var reach = width * Half;
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var distance = Distance(points, closed, new(x + Half, y + Half));
                var alpha = pixels[(((y * Side) + x) * PixelBytes) + AlphaIndex];
                if ((distance < reach - Margin && alpha != byte.MaxValue) || (distance > reach + Margin && alpha != 0))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets the distance from a point to the nearest point on the line.</summary>
    /// <param name="points">The line's points.</param>
    /// <param name="closed">Whether the line is closed.</param>
    /// <param name="point">The point.</param>
    /// <returns>The distance.</returns>
    private static float Distance(Vector2[] points, bool closed, Vector2 point)
    {
        var nearest = float.MaxValue;
        var last = closed ? points.Length : points.Length - 1;
        for (var index = 0; index < last; index++)
        {
            var from = points[index];
            var to = points[(index + 1) % points.Length];
            var run = to - from;
            var length = run.LengthSquared();
            var t = length <= 0 ? 0 : Math.Clamp(Vector2.Dot(point - from, run) / length, 0, 1);
            nearest = MathF.Min(nearest, Vector2.Distance(point, from + (run * t)));
        }

        return nearest;
    }

    /// <summary>Draws the fixed horizontal line.</summary>
    /// <param name="stroke">The stroke.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>The frame.</returns>
    private static ImageFrame Draw(ImageStroke stroke, CancellationToken cancellationToken)
    {
        var frame = ImageFrame.Create(new(Side, Side));
        var outline = new ImagePath();
        ImageStrokes.Outline([new(LineStart, LineRow + Half), new(LineEnd, LineRow + Half)], false, stroke, outline);
        ImageShapes.Fill(frame, outline, White, ImageFillRule.NonZero, cancellationToken);
        return frame;
    }

    /// <summary>Reads a pixel's alpha.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The alpha.</returns>
    private static byte Alpha(ImageFrame frame, int x, int y) => frame.Pixels[(((y * Side) + x) * PixelBytes) + AlphaIndex];

    /// <summary>A generated line.</summary>
    /// <param name="Points">The points.</param>
    /// <param name="Width">The stroke width.</param>
    /// <param name="Closed">Whether the line is closed.</param>
    private sealed record StrokeCase(Vector2[] Points, float Width, bool Closed);
}
