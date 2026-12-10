// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks filling paths against exact per-pixel areas.</summary>
public sealed class ImageShapesTests
{
    /// <summary>The generated polygons.</summary>
    private const int Cases = 1_500;

    /// <summary>The largest generated image side.</summary>
    private const int LargestSide = 12;

    /// <summary>How far generated points may lie outside the image.</summary>
    private const float Overhang = 4;

    /// <summary>The most generated corners.</summary>
    private const int MostCorners = 8;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The allowed difference from the reference, for float sums that land on a rounding boundary.</summary>
    private const int Leeway = 1;

    /// <summary>The largest channel value.</summary>
    private const double ChannelMax = 255;

    /// <summary>Half a step.</summary>
    private const double Half = 0.5;

    /// <summary>The even-odd period.</summary>
    private const double Period = 2;

    /// <summary>A side length for the fixed shapes.</summary>
    private const int Side = 6;

    /// <summary>Opaque white.</summary>
    private static readonly ImageColor White = new(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);

    /// <summary>Gets generated corner coordinates, in pairs, for four to eight corners.</summary>
    private static Gen<float[]> Coordinates { get; } =
        Gen.Single[-Overhang, LargestSide + Overhang].Array[Gen.Int[PixelBytes + PixelBytes, MostCorners + MostCorners]];

    /// <summary>Gets generated polygons.</summary>
    private static Gen<ShapeCase> Shapes { get; } =
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Coordinates, Gen.Bool, NewCase);

    /// <summary>Checks a rectangle on whole pixels covers exactly its pixels.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fill_WholePixelRectangle_CoversExactlyItsPixels(CancellationToken cancellationToken)
    {
        const int Three = 3;
        const int Two = 2;
        using var frame = ImageFrame.Create(new(Side, Side));
        ImageShapes.Fill(frame, new ImagePath().AddRectangle(new(1, 1), new(Three, Two)), White, ImageFillRule.NonZero, cancellationToken);
        var inside = 0;
        for (var at = AlphaIndex; at < frame.Pixels.Length; at += PixelBytes)
        {
            inside += frame.Pixels[at] == byte.MaxValue ? 1 : 0;
        }

        await Assert.That(inside).IsEqualTo(Three * Two);
        await Assert.That(frame.Pixels[((Side + 1) * PixelBytes) + AlphaIndex]).IsEqualTo(byte.MaxValue);
        await Assert.That(frame.Pixels[AlphaIndex]).IsEqualTo((byte)0);
    }

    /// <summary>Checks a rectangle on half pixels covers its edge pixels by half.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fill_HalfPixelRectangle_CoversEdgesByHalf(CancellationToken cancellationToken)
    {
        const float HalfPixel = 0.5F;
        const byte HalfCovered = 0x80;
        using var frame = ImageFrame.Create(new(Side, 1));
        ImageShapes.Fill(frame, new ImagePath().AddRectangle(new(HalfPixel, 0), new(1, 1)), White, ImageFillRule.NonZero, cancellationToken);
        await Assert.That(frame.Pixels[AlphaIndex]).IsEqualTo(HalfCovered);
        await Assert.That(frame.Pixels[PixelBytes + AlphaIndex]).IsEqualTo(HalfCovered);
    }

    /// <summary>Checks two nested squares wound the same way make a hole under the even-odd rule and none under non-zero.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="centreAlpha">The centre pixel's alpha expected.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageFillRule.NonZero, byte.MaxValue)]
    [Arguments(ImageFillRule.EvenOdd, (byte)0)]
    public async Task Fill_NestedSquares_FollowTheRule(ImageFillRule rule, byte centreAlpha, CancellationToken cancellationToken)
    {
        const int Inner = 2;
        using var frame = ImageFrame.Create(new(Side, Side));
        var path = new ImagePath().AddRectangle(Vector2.Zero, new(Side, Side)).AddRectangle(new(Inner, Inner), new(Inner, Inner));
        ImageShapes.Fill(frame, path, White, rule, cancellationToken);
        await Assert.That(frame.Pixels[(((Inner * Side) + Inner) * PixelBytes) + AlphaIndex]).IsEqualTo(centreAlpha);
    }

    /// <summary>Checks every generated polygon's coverage matches the exact winding-weighted area of each pixel.</summary>
    [Test]
    public void Fill_GeneratedPolygons_MatchExactAreas() =>
        Shapes.Sample(Matches, seed: "8pLz2Kw5nQr7", iter: Cases, threads: 1, print: Describe);

    /// <summary>Describes a case for a failure message.</summary>
    /// <param name="shape">The case.</param>
    /// <returns>The size, rule and corners.</returns>
    private static string Describe(ShapeCase shape) =>
        $"{shape.Size.Width}x{shape.Size.Height} {shape.Rule} {string.Join(' ', shape.Corners.Select(static corner => corner.ToString()))}";

    /// <summary>Makes a generated case.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="coordinates">The corners' coordinates, in pairs.</param>
    /// <param name="evenOdd">Whether to use the even-odd rule.</param>
    /// <returns>The case.</returns>
    private static ShapeCase NewCase(int width, int height, float[] coordinates, bool evenOdd)
    {
        var corners = new Vector2[coordinates.Length >> 1];
        for (var index = 0; index < corners.Length; index++)
        {
            corners[index] = new(coordinates[index + index], coordinates[index + index + 1]);
        }

        return new(new(width, height), corners, evenOdd ? ImageFillRule.EvenOdd : ImageFillRule.NonZero);
    }

    /// <summary>Fills one generated polygon in white on clear and compares each alpha with the exact area.</summary>
    /// <param name="shape">The case.</param>
    /// <returns>Whether every pixel is within the leeway.</returns>
    private static bool Matches(ShapeCase shape)
    {
        var (size, corners, rule) = shape;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        ImageShapes.Fill(pixels, ImageBufferLayout.Packed(size), new ImagePath().AddPolygon(corners), Matrix3x2.Identity, White, rule, CancellationToken.None);
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var winding = Math.Abs(ClippedArea(corners, x, y));
                if (rule == ImageFillRule.EvenOdd)
                {
                    winding %= Period;
                    winding = winding > 1 ? Period - winding : winding;
                }

                var expected = Math.Floor((Math.Min(winding, 1) * ChannelMax) + Half);
                if (Math.Abs(pixels[(((y * size.Width) + x) * PixelBytes) + AlphaIndex] - expected) > Leeway)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Clips the polygon to one pixel's square and gets its signed area, which is the pixel's integral of winding.</summary>
    /// <param name="corners">The polygon.</param>
    /// <param name="x">The pixel's column.</param>
    /// <param name="y">The pixel's row.</param>
    /// <returns>The signed area.</returns>
    private static double ClippedArea(Vector2[] corners, int x, int y)
    {
        var points = corners.Select(static corner => new Vector2D(corner.X, corner.Y)).ToList();
        points = Clip(points, point => point.X >= x, (a, b) => Cross(a, b, x, true));
        points = Clip(points, point => point.X <= x + 1, (a, b) => Cross(a, b, x + 1, true));
        points = Clip(points, point => point.Y >= y, (a, b) => Cross(a, b, y, false));
        points = Clip(points, point => point.Y <= y + 1, (a, b) => Cross(a, b, y + 1, false));
        double area = 0;
        for (var index = 0; index < points.Count; index++)
        {
            var a = points[index];
            var b = points[(index + 1) % points.Count];
            area += (a.X * b.Y) - (b.X * a.Y);
        }

        return area * Half;
    }

    /// <summary>Clips a polygon against one side of a square, by Sutherland-Hodgman, which keeps the integral of winding.</summary>
    /// <param name="points">The polygon.</param>
    /// <param name="inside">Whether a point is on the kept side.</param>
    /// <param name="cross">Finds where a segment crosses the side.</param>
    /// <returns>The clipped polygon.</returns>
    private static List<Vector2D> Clip(List<Vector2D> points, Func<Vector2D, bool> inside, Func<Vector2D, Vector2D, Vector2D> cross)
    {
        var result = new List<Vector2D>();
        for (var index = 0; index < points.Count; index++)
        {
            var current = points[index];
            var previous = points[(index + points.Count - 1) % points.Count];
            var currentIn = inside(current);
            if (currentIn != inside(previous))
            {
                result.Add(cross(previous, current));
            }

            if (currentIn)
            {
                result.Add(current);
            }
        }

        return result;
    }

    /// <summary>Finds where a segment crosses a vertical or horizontal line.</summary>
    /// <param name="a">The start.</param>
    /// <param name="b">The end.</param>
    /// <param name="edge">The line's coordinate.</param>
    /// <param name="vertical">Whether the line is vertical.</param>
    /// <returns>The crossing.</returns>
    private static Vector2D Cross(Vector2D a, Vector2D b, double edge, bool vertical)
    {
        var t = vertical ? (edge - a.X) / (b.X - a.X) : (edge - a.Y) / (b.Y - a.Y);
        return new(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
    }

    /// <summary>A point in double precision.</summary>
    /// <param name="X">The column.</param>
    /// <param name="Y">The row.</param>
    private readonly record struct Vector2D(double X, double Y);

    /// <summary>A generated polygon.</summary>
    /// <param name="Size">The image size.</param>
    /// <param name="Corners">The corners.</param>
    /// <param name="Rule">The fill rule.</param>
    private sealed record ShapeCase(ImageSize Size, Vector2[] Corners, ImageFillRule Rule);
}
