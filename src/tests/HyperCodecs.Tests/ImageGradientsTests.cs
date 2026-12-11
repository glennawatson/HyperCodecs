// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks gradients against positions worked out in double precision.</summary>
public sealed class ImageGradientsTests
{
    /// <summary>The generated gradients.</summary>
    private const int Cases = 400;

    /// <summary>The image width.</summary>
    private const int Width = 37;

    /// <summary>The image height.</summary>
    private const int Height = 5;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>Half a pixel, for pixel centres.</summary>
    private const double Half = 0.5;

    /// <summary>The farthest a generated point lies from the image.</summary>
    private const float Reach = 60;

    /// <summary>The smallest generated radius.</summary>
    private const float SmallestRadius = 0.5F;

    /// <summary>The allowed difference in table entries between float and double positions.</summary>
    private const int EntryLeeway = 2;

    /// <summary>The reflect period.</summary>
    private const double Period = 2;

    /// <summary>The shortest generated linear gradient, in pixels.</summary>
    private const float ShortestLine = 1F / 64;

    /// <summary>The index of blue in a pixel.</summary>
    private const int BlueIndex = 2;

    /// <summary>The shift of alpha in a pixel word.</summary>
    private const int AlphaShift = 24;

    /// <summary>Opaque red.</summary>
    private static readonly ImageColor Red = new(byte.MaxValue, 0, 0, byte.MaxValue);

    /// <summary>Opaque blue.</summary>
    private static readonly ImageColor Blue = new(0, 0, byte.MaxValue, byte.MaxValue);

    /// <summary>Gets generated gradients.</summary>
    private static Gen<GradientCase> Gradients { get; } =
        Gen.Select(Gen.Int[0, 2], Gen.Int[0, 2], Gen.Single[-Reach, Reach].Array[PixelBytes], Gen.Single[SmallestRadius, Reach], NewCase);

    /// <summary>Checks a horizontal red-to-blue gradient starts red, ends blue and is purple between.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fill_Linear_RunsFromFirstToLastStop(CancellationToken cancellationToken)
    {
        const int Middle = Width / 2;
        const byte Halfway = 0x80;
        const int Leeway = 4;
        using var frame = ImageFrame.Create(new(Width, 1));
        var gradient = ImageGradient.Linear(Vector2.Zero, new(Width, 0), [new(0, Red), new(1, Blue)], ImageGradientSpread.Pad);
        ImageGradients.Fill(frame, new(0, 0, Width, 1), gradient, ImageBlendMode.Source, cancellationToken);
        await Assert.That(frame.Pixels[0]).IsGreaterThan((byte)(byte.MaxValue - (Leeway + Leeway)));
        await Assert.That(frame.Pixels[((Width - 1) * PixelBytes) + BlueIndex]).IsGreaterThan((byte)(byte.MaxValue - (Leeway + Leeway)));
        await Assert.That((int)frame.Pixels[Middle * PixelBytes]).IsBetween(Halfway - (Leeway * PixelBytes), Halfway + (Leeway * PixelBytes));
    }

    /// <summary>Checks that covering a blue row with red either replaces or adds to it, including the last partial vector.</summary>
    /// <param name="blend">The rule for combining the colours.</param>
    /// <param name="expected">The colour of every resulting pixel in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels the fills.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(ImageBlendMode.SourceOver, "FF0000FF")]
    [Arguments(ImageBlendMode.Plus, "FF00FFFF")]
    public async Task Fill_SolidGradient_BlendsTheWholeRow(ImageBlendMode blend, string expected, CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(Width, 1));
        var area = ImageRectangle.Cover(frame.Size);
        ImageFill.Fill(frame, area, Blue, ImageBlendMode.Source, cancellationToken);
        var gradient = ImageGradient.Linear(Vector2.Zero, Vector2.UnitX, [new(0, Red), new(1, Red)], ImageGradientSpread.Pad);
        ImageGradients.Fill(frame, area, gradient, blend, cancellationToken);
        await Assert.That(Convert.ToHexString(frame.Pixels)).IsEqualTo(string.Concat(Enumerable.Repeat(expected, Width)));
    }

    /// <summary>Checks that painting outside the frame leaves the pixels alone, and unknown modes are refused.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Fill_OutsideFrame_LeavesThePixelAndRejectsUnknownBlend(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(1, 1));
        var gradient = ImageGradient.Linear(Vector2.Zero, Vector2.UnitX, [new(0, Red), new(1, Red)], ImageGradientSpread.Pad);
        var outside = new ImageRectangle(1, 0, 1, 1);
        ImageGradients.Fill(frame, outside, gradient, ImageBlendMode.Source, cancellationToken);
        await Assert.That(Convert.ToHexString(frame.Pixels)).IsEqualTo("00000000");
        await Assert.That(() => ImageGradients.Fill(frame, outside, gradient, (ImageBlendMode)(-1), cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks a fade from red to clear keeps red at full strength for its alpha, since stops blend premultiplied.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Linear_FadeToClear_BlendsPremultiplied()
    {
        var gradient = ImageGradient.Linear(Vector2.Zero, Vector2.UnitX, [new(0, Red), new(1, default)], ImageGradientSpread.Pad);
        var middle = gradient.Table[ImageGradient.TableLength >> 1];
        await Assert.That((byte)middle).IsEqualTo((byte)(middle >> AlphaShift)).Because("premultiplied red at full strength equals its alpha");
    }

    /// <summary>Checks stops out of order are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Linear_StopsOutOfOrder_Throws() =>
        await Assert.That(static () => ImageGradient.Linear(Vector2.Zero, Vector2.UnitX, [new(1, Red), new(0, Blue)], ImageGradientSpread.Pad))
            .Throws<ArgumentException>();

    /// <summary>Checks a radial gradient filled through a circle paints only the circle.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fill_RadialThroughCircle_PaintsOnlyTheCircle(CancellationToken cancellationToken)
    {
        const int Side = 9;
        const float Centre = 4.5F;
        const float Radius = 3;
        using var frame = ImageFrame.Create(new(Side, Side));
        var gradient = ImageGradient.Radial(new(Centre, Centre), Radius, [new(0, Red), new(1, Blue)], ImageGradientSpread.Pad);
        ImageShapes.Fill(frame, new ImagePath().AddEllipse(new(Centre, Centre), new(Radius, Radius)), gradient, ImageFillRule.NonZero, cancellationToken);
        const int CentreIndex = ((Side * (Side / 2)) + (Side / 2)) * PixelBytes;
        await Assert.That(frame.Pixels[CentreIndex]).IsGreaterThan((byte)(byte.MaxValue - PixelBytes - PixelBytes));
        await Assert.That(frame.Pixels[PixelBytes - 1]).IsEqualTo((byte)0);
    }

    /// <summary>Checks adding a gradient stops each channel at its largest value.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fill_Plus_StopsAtTheLargestValue(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(Width, 1));
        frame.Pixels.Fill(byte.MaxValue);
        var gradient = ImageGradient.Linear(Vector2.Zero, new(Width, 0), [new(0, Red), new(1, Blue)], ImageGradientSpread.Pad);
        ImageGradients.Fill(frame, new(0, 0, Width, 1), gradient, ImageBlendMode.Plus, cancellationToken);
        await Assert.That(frame.Pixels.ToArray().All(static value => value == byte.MaxValue)).IsTrue();
    }

    /// <summary>Checks every generated gradient's pixels come from the table entry for their exact position.</summary>
    [Test]
    public void Fill_GeneratedGradients_PickTheEntryForEachPosition() =>
        Gradients.Sample(Matches, seed: "4rVk9Qe2xMp1", iter: Cases, threads: 1, print: static shape => shape.ToString());

    /// <summary>Makes a generated case.</summary>
    /// <param name="kind">The shape, as a number.</param>
    /// <param name="spread">The spread, as a number.</param>
    /// <param name="points">Two points' coordinates.</param>
    /// <param name="radius">The radius.</param>
    /// <returns>The case.</returns>
    private static GradientCase NewCase(int kind, int spread, float[] points, float radius)
    {
        var origin = new Vector2(points[0], points[1]);
        var toward = new Vector2(points[BlueIndex], points[PixelBytes - 1]);

        // A line much shorter than a pixel repeats far faster than pixels sample it, so no reference, even in double precision, settles its colours.
        toward = Vector2.Distance(origin, toward) < ShortestLine ? origin + Vector2.UnitX : toward;
        return new((ImageGradientKind)kind, (ImageGradientSpread)spread, origin, toward, radius);
    }

    /// <summary>Paints one generated gradient and checks each pixel against the double-precision position.</summary>
    /// <param name="shape">The case.</param>
    /// <returns>Whether every pixel's colour is a near table entry.</returns>
    private static bool Matches(GradientCase shape)
    {
        var gradient = Make(shape);
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        ImageGradients.Fill(pixels, ImageBufferLayout.Packed(size), new(0, 0, Width, Height), gradient, ImageBlendMode.Source, CancellationToken.None);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var actual = BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(((y * Width) + x) * PixelBytes));
                if (!NearEntry(gradient, Entry(shape, x + Half, y + Half), actual))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks a colour is one of the table entries near an index, allowing for float rounding and the turn's seam.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="entry">The exact entry.</param>
    /// <param name="actual">The painted colour.</param>
    /// <returns>Whether it is near.</returns>
    private static bool NearEntry(ImageGradient gradient, int entry, uint actual)
    {
        var length = ImageGradient.TableLength;
        for (var offset = -EntryLeeway; offset <= EntryLeeway; offset++)
        {
            if (gradient.Table[(((entry + offset) % length) + length) % length] == actual)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Makes the gradient for a case, with stops that make every table entry distinct enough to compare.</summary>
    /// <param name="shape">The case.</param>
    /// <returns>The gradient.</returns>
    private static ImageGradient Make(GradientCase shape)
    {
        ImageGradientStop[] stops = [new(0, Red), new(1, Blue)];
        return shape.Kind switch
        {
            ImageGradientKind.Linear => ImageGradient.Linear(shape.Origin, shape.Toward, stops, shape.Spread),
            ImageGradientKind.Radial => ImageGradient.Radial(shape.Origin, shape.Radius, stops, shape.Spread),
            _ => ImageGradient.Conic(shape.Origin, shape.Radius, stops),
        };
    }

    /// <summary>Gets the exact table entry for a point.</summary>
    /// <param name="shape">The case.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The entry.</returns>
    private static int Entry(GradientCase shape, double x, double y)
    {
        var position = Position(shape, x, y);
        var spread = shape.Kind == ImageGradientKind.Conic ? ImageGradientSpread.Repeat : shape.Spread;
        var folded = spread switch
        {
            ImageGradientSpread.Pad => Math.Clamp(position, 0, 1),
            ImageGradientSpread.Repeat => position - Math.Floor(position),
            _ => 1 - Math.Abs((((position / Period) - Math.Floor(position / Period)) * Period) - 1),
        };
        return (int)Math.Floor((folded * (ImageGradient.TableLength - 1)) + Half);
    }

    /// <summary>Gets a point's position along a case's gradient.</summary>
    /// <param name="shape">The case.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The position.</returns>
    private static double Position(GradientCase shape, double x, double y)
    {
        var dx = x - shape.Origin.X;
        var dy = y - shape.Origin.Y;
        switch (shape.Kind)
        {
            case ImageGradientKind.Linear:
            {
                double ax = shape.Toward.X - shape.Origin.X;
                double ay = shape.Toward.Y - shape.Origin.Y;
                var length = (ax * ax) + (ay * ay);
                return length > 0 ? ((dx * ax) + (dy * ay)) / length : 0;
            }

            case ImageGradientKind.Radial:
            {
                return Math.Sqrt((dx * dx) + (dy * dy)) / shape.Radius;
            }

            default:
            {
                return (Math.Atan2(dy, dx) - double.DegreesToRadians(shape.Radius)) / Math.Tau;
            }
        }
    }

    /// <summary>A generated gradient.</summary>
    /// <param name="Kind">The shape.</param>
    /// <param name="Spread">The spread.</param>
    /// <param name="Origin">The start or centre.</param>
    /// <param name="Toward">The end, for a linear gradient.</param>
    /// <param name="Radius">The radius, or the conic start in degrees.</param>
    private sealed record GradientCase(ImageGradientKind Kind, ImageGradientSpread Spread, Vector2 Origin, Vector2 Toward, float Radius);
}
