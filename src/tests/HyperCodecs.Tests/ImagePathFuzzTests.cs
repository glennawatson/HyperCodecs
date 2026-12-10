// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks filled paths against simpler operations they must agree with, for generated shapes.</summary>
public sealed class ImagePathFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 300;

    /// <summary>The canvas edge in pixels.</summary>
    private const int Edge = 32;

    /// <summary>The largest coordinate of a generated polygon before it is moved.</summary>
    private const int PolygonReach = Edge / 2;

    /// <summary>The fewest corners of a generated polygon.</summary>
    private const int FewestCorners = 3;

    /// <summary>The most corners of a generated polygon.</summary>
    private const int MostCorners = 9;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>
    /// The most a byte may differ after a move or a reversal. Edge crossings are worked out in single precision from absolute
    /// coordinates, so moving or reversing a shape can round a crossing the other way: one step in 255, in about one case in ten.
    /// </summary>
    private const int RoundingStep = 1;

    /// <summary>The canvas size.</summary>
    private static readonly ImageSize Size = new(Edge, Edge);

    /// <summary>Checks a rectangle path with whole-pixel corners paints exactly what an area fill paints, over any background.</summary>
    [Test]
    public void Fill_WholePixelRectangle_MatchesTheAreaFill() =>
        Gen.Select(Gen.Int[0, Edge - 1], Gen.Int[0, Edge - 1], Gen.Int[1, Edge], Gen.Int[1, Edge], Gen.UInt, Gen.Int, Rectangle)
            .Sample(RectangleMatches, seed: "0zFv7Wc4kX2l", iter: Cases, threads: 1);

    /// <summary>Checks moving a polygon by whole pixels moves its pixels by the same amount and changes nothing else.</summary>
    [Test]
    public void Fill_WholePixelTranslation_ShiftsThePixels() =>
        Gen.Select(Polygon(), Gen.Int[0, PolygonReach - 1], Gen.Int[0, PolygonReach - 1], Gen.Bool, static (points, x, y, evenOdd) => new PolygonCase(points, new(x, y), evenOdd))
            .Sample(TranslationMatches, seed: "1aGw8Xd5lY3m", iter: Cases, threads: 1);

    /// <summary>Checks reversing the order of a polygon's corners gives the same coverage under either fill rule.</summary>
    [Test]
    public void Fill_ReversedPolygon_CoversTheSamePixels() =>
        Gen.Select(Polygon(), Gen.Bool, static (points, evenOdd) => new PolygonCase(points, Vector2.Zero, evenOdd))
            .Sample(ReversalMatches, seed: "2bHx9Ye6mZ4n", iter: Cases, threads: 1);

    /// <summary>Generates polygon corners on a quarter-pixel grid.</summary>
    /// <returns>The generator.</returns>
    private static Gen<Vector2[]> Polygon()
    {
        const float Step = 0.25F;
        const int Steps = PolygonReach * 4;
        return Gen.Select(Gen.Int[0, Steps], Gen.Int[0, Steps], static (x, y) => new Vector2(x * Step, y * Step)).Array[FewestCorners, MostCorners];
    }

    /// <summary>Builds a rectangle case clipped to the canvas.</summary>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width before clipping.</param>
    /// <param name="height">The height before clipping.</param>
    /// <param name="color">The colour as four packed bytes.</param>
    /// <param name="seed">The background seed.</param>
    /// <returns>The case.</returns>
    private static RectangleCase Rectangle(int x, int y, int width, int height, uint color, int seed)
    {
        var bytes = BitConverter.GetBytes(color);
        const int Third = 2;
        const int Fourth = 3;
        return new(new(x, y, Math.Min(width, Edge - x), Math.Min(height, Edge - y)), new(bytes[0], bytes[1], bytes[Third], bytes[Fourth]), seed);
    }

    /// <summary>Fills the rectangle both ways and compares.</summary>
    /// <param name="test">The case.</param>
    /// <returns>Whether the bytes are the same.</returns>
    private static bool RectangleMatches(RectangleCase test)
    {
        using var background = ImageFrame.Create(Size);
        new SeededRandom(test.Seed).NextBytes(background.Pixels);
        ImageAlpha.Premultiply(background.Pixels, background.Pixels);
        using var byPath = ImageFrame.Create(Size);
        using var byArea = ImageFrame.Create(Size);
        background.Pixels.CopyTo(byPath.Pixels);
        background.Pixels.CopyTo(byArea.Pixels);
        var area = test.Area;
        ImageShapes.Fill(byPath, new ImagePath().AddRectangle(new(area.X, area.Y), new(area.Width, area.Height)), test.Color, ImageFillRule.NonZero, CancellationToken.None);
        ImageFill.Fill(byArea, area, test.Color, ImageBlendMode.SourceOver, CancellationToken.None);
        return byPath.Pixels.SequenceEqual(byArea.Pixels);
    }

    /// <summary>Fills the polygon in place and moved, and compares the moved result with the first shifted.</summary>
    /// <param name="test">The case.</param>
    /// <returns>Whether the pixels moved exactly.</returns>
    private static bool TranslationMatches(PolygonCase test)
    {
        var rule = test.EvenOdd ? ImageFillRule.EvenOdd : ImageFillRule.NonZero;
        var path = new ImagePath().AddPolygon(test.Points);
        var still = Draw(path, Matrix3x2.Identity, rule);
        var moved = Draw(path, Matrix3x2.CreateTranslation(test.Offset), rule);
        var dx = (int)test.Offset.X;
        var dy = (int)test.Offset.Y;
        for (var y = 0; y < Edge; y++)
        {
            for (var x = 0; x < Edge; x++)
            {
                var fromX = x - dx;
                var fromY = y - dy;
                var expected = fromX >= 0 && fromY >= 0 ? still.AsSpan(((fromY * Edge) + fromX) * PixelBytes, PixelBytes) : default;
                var actual = moved.AsSpan(((y * Edge) + x) * PixelBytes, PixelBytes);
                if (expected.IsEmpty ? actual.ContainsAnyExcept((byte)0) : !Near(actual, expected))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Fills the polygon forwards and backwards and compares.</summary>
    /// <param name="test">The case.</param>
    /// <returns>Whether the bytes are the same.</returns>
    private static bool ReversalMatches(PolygonCase test)
    {
        var rule = test.EvenOdd ? ImageFillRule.EvenOdd : ImageFillRule.NonZero;
        var reversed = test.Points.ToArray();
        Array.Reverse(reversed);
        return Near(Draw(new ImagePath().AddPolygon(test.Points), Matrix3x2.Identity, rule), Draw(new ImagePath().AddPolygon(reversed), Matrix3x2.Identity, rule));
    }

    /// <summary>Checks two runs of bytes differ by no more than one rounding step anywhere.</summary>
    /// <param name="actual">The bytes drawn.</param>
    /// <param name="expected">The bytes expected.</param>
    /// <returns>Whether they are within the step.</returns>
    private static bool Near(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> expected)
    {
        for (var at = 0; at < actual.Length; at++)
        {
            if (Math.Abs(actual[at] - expected[at]) > RoundingStep)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Fills a path in white onto a clear canvas.</summary>
    /// <param name="path">The path.</param>
    /// <param name="transform">The transform.</param>
    /// <param name="rule">The fill rule.</param>
    /// <returns>The pixels.</returns>
    private static byte[] Draw(ImagePath path, Matrix3x2 transform, ImageFillRule rule)
    {
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        var white = new ImageColor(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);
        ImageShapes.Fill(pixels, ImageBufferLayout.Packed(Size), path, transform, white, rule, CancellationToken.None);
        return pixels;
    }

    /// <summary>A rectangle fill case.</summary>
    /// <param name="Area">The area, inside the canvas.</param>
    /// <param name="Color">The colour.</param>
    /// <param name="Seed">The background seed.</param>
    private sealed record RectangleCase(ImageRectangle Area, ImageColor Color, int Seed);

    /// <summary>A polygon fill case.</summary>
    /// <param name="Points">The corners.</param>
    /// <param name="Offset">The whole-pixel move.</param>
    /// <param name="EvenOdd">Whether the even-odd rule is used.</param>
    private sealed record PolygonCase(Vector2[] Points, Vector2 Offset, bool EvenOdd);
}
