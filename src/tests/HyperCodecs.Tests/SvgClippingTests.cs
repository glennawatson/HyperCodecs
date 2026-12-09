// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks SVG clipping through the public renderer with exact coverage expectations.</summary>
public sealed class SvgClippingTests
{
    /// <summary>The width of each test image in pixels.</summary>
    private const int Width = 12;

    /// <summary>The height of each test image in pixels.</summary>
    private const int Height = 8;

    /// <summary>The number of generated inputs per clipping property.</summary>
    private const int Cases = 96;

    /// <summary>The reproducible initial state for generated clipping cases.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Opaque red in straight-alpha packed little-endian RGBA.</summary>
    private const uint Red = 0xFF0000FF;

    /// <summary>Red with two of the four subpixel coverage lanes.</summary>
    private const uint HalfRed = 0x800000FF;

    /// <summary>The output viewport used to evaluate geometric clips.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>Checks that sibling silhouettes are unioned irrespective of their paints and hidden children do not contribute.</summary>
    /// <param name="cancellationToken">Cancels rendering the test document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_OverlappingClipShapes_UnionsVisibleGeometry(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <defs display="none">
                <clipPath id="aperture">
                  <rect width="5" height="8" fill="none"/>
                  <rect x="3" width="5" height="8" opacity="0"/>
                  <rect x="9" width="3" height="8" visibility="hidden"/>
                  <rect x="9" width="3" height="8" display="none"/>
                </clipPath>
              </defs>
              <rect width="12" height="8" fill="red" clip-path="url(#aperture)"/>
            </svg>
            """,
            cancellationToken);

        const int Overlap = 4;
        const int RightChild = 7;
        const int HiddenChild = 10;
        await Assert.That(Pixel(pixels, 0, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, Overlap, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, RightChild, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, RightChild + 1, 1)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, HiddenChild, 1)).IsEqualTo(0U);
    }

    /// <summary>Checks that a clip child is intersected before its silhouette enters the sibling union.</summary>
    /// <param name="cancellationToken">Cancels rendering the test document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ChildAndDefinitionClips_IntersectsInOrder(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <clipPath id="left"><rect width="4" height="8"/></clipPath>
              <clipPath id="top"><rect width="12" height="5"/></clipPath>
              <clipPath id="outside" clip-path="url(#top)">
                <rect width="8" height="8" clip-path="url(#left)"/>
                <rect x="7" width="3" height="8"/>
              </clipPath>
              <g style="clip-path:url('#outside')">
                <rect width="12" height="8" fill="red"/>
              </g>
            </svg>
            """,
            cancellationToken);

        const int Gap = 5;
        const int RightChild = 8;
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, Gap, 1)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, RightChild, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, RightChild, Gap)).IsEqualTo(0U);
    }

    /// <summary>Checks that even-odd clipping comes from the definition tree, not fill-rule or the clipped graphic.</summary>
    /// <param name="cancellationToken">Cancels rendering the test document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CompoundClipPath_InheritsClipRule(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <defs clip-rule="evenodd">
                <clipPath id="ring">
                  <path d="M0 0H8V8H0Z M2 2H6V6H2Z" fill-rule="nonzero"/>
                </clipPath>
              </defs>
              <rect width="12" height="8" fill="red" clip-path="url(#ring)" clip-rule="nonzero"/>
            </svg>
            """,
            cancellationToken);

        const int Hole = 3;
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, Hole, Hole)).IsEqualTo(0U);
    }

    /// <summary>Checks a partial boundary where a path clip meets the nested viewport clip.</summary>
    /// <param name="cancellationToken">Cancels rendering the test document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ViewportAndShapeClips_IntersectsSubpixelCoverage(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <clipPath id="left" transform="translate(.5 0)">
                <path d="M0 0H4V8H0Z" transform="translate(-1 0)"/>
              </clipPath>
              <svg x="4" y="2" width="6" height="4" viewBox="0 0 6 4">
                <rect x="-3" y="-2" width="12" height="8" fill="red" clip-path="url(#left)"/>
              </svg>
            </svg>
            """,
            cancellationToken);

        const int Inside = 6;
        const int AboveViewport = 1;
        const int Top = 2;
        const int LeftOfViewport = 3;
        await Assert.That(Pixel(pixels, Inside, Top)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, Inside + 1, Top)).IsEqualTo(HalfRed);
        await Assert.That(Pixel(pixels, LeftOfViewport, Top)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, Inside, AboveViewport)).IsEqualTo(0U);
    }

    /// <summary>Distinguishes an existing empty definition from a missing, wrong-type or external reference.</summary>
    /// <param name="reference">The URL in the clip-path property.</param>
    /// <param name="expected">The surviving pixel value.</param>
    /// <param name="cancellationToken">Cancels rendering the test document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("url(#empty)", 0U)]
    [Arguments("url(#missing)", Red)]
    [Arguments("url(#wrong)", Red)]
    [Arguments("url(https://example.invalid/shapes.svg#empty)", Red)]
    public async Task Render_LocalClipReference_ResolvesOnlyClipPathElements(string reference, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(
            $"""
            <svg xmlns="http://www.w3.org/2000/svg">
              <defs><clipPath id="empty"/><rect id="wrong" width="1" height="1"/></defs>
              <rect width="12" height="8" fill="red" clip-path="{reference}"/>
            </svg>
            """,
            cancellationToken);

        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(expected);
    }

    /// <summary>Checks box clipping in normalized coordinates with the target's transform applied last.</summary>
    /// <param name="cancellationToken">Cancels rendering the test document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ObjectBoundingBoxClip_UsesUnstrokedTargetBounds(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <clipPath id="inset" clipPathUnits="objectBoundingBox" transform="translate(.125 0)">
                <rect x=".125" width=".5" height="100%"/>
              </clipPath>
              <rect x="1" y="1" width="8" height="4" fill="red" stroke="red" stroke-width="2"
                    transform="translate(1 1)" clip-path="url(#inset)"/>
            </svg>
            """,
            cancellationToken);

        const int Left = 4;
        const int Right = 8;
        const int Top = 2;
        await Assert.That(Pixel(pixels, Left - 1, Top)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, Left, Top)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, Right - 1, Top)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, Right, Top)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, Left, Top - 1)).IsEqualTo(0U);
    }

    /// <summary>Checks that a horizontal stroke ignores an object-box clip when its geometry has no height.</summary>
    /// <param name="cancellationToken">Cancels rendering the test document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_DegenerateObjectBounds_IgnoresBoxClip(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <clipPath id="empty" clipPathUnits="objectBoundingBox"/>
              <line x1="1" y1="4" x2="9" y2="4" stroke="red" stroke-width="2" clip-path="url(#empty)"/>
            </svg>
            """,
            cancellationToken);

        const int Row = 4;
        await Assert.That(Pixel(pixels, Row, Row)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, Row, Row + 1)).IsEqualTo(0U);
    }

    /// <summary>Checks that a cyclic nested reference does not recursively expand or erase the definition's own shape.</summary>
    /// <param name="cancellationToken">Cancels rendering the test document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CircularClip_IgnoresTheCircularLink(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <clipPath id="loop" clip-path="url(#loop)"><rect width="6" height="8"/></clipPath>
              <rect width="12" height="8" fill="red" clip-path="url(#loop)"/>
            </svg>
            """,
            cancellationToken);

        const int FirstOutside = 6;
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, FirstOutside, 1)).IsEqualTo(0U);
    }

    /// <summary>Checks that generated integer-coordinate clip unions and intersections match their pixel predicates.</summary>
    /// <param name="cancellationToken">Cancels generating and rendering each clip case.</param>
    [Test]
    public void Render_GeneratedClipRectangles_MatchesBooleanCoverage(CancellationToken cancellationToken) =>
        Gen.Select(
            Gen.Int[0, Width],
            Gen.Int[0, Width],
            Gen.Int[0, Width],
            Gen.Int[0, Height],
            static (leftWidth, rightStart, rightWidth, topHeight) => new ClipRectangles(leftWidth, rightStart, rightWidth, topHeight))
            .Sample(rectangles => MatchesUnion(rectangles, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Checks that a percentage half-box matches its absolute counterpart across generated object bounds.</summary>
    /// <param name="cancellationToken">Cancels generating and rendering each clip case.</param>
    [Test]
    public void Render_GeneratedObjectBounds_MatchesAbsoluteCoordinates(CancellationToken cancellationToken)
    {
        const int MaximumOffset = 4;
        const int HalfMaximumWidth = 4;
        Gen.Select(
            Gen.Int[0, MaximumOffset],
            Gen.Int[1, HalfMaximumWidth],
            static (origin, halfWidth) => new ObjectExtent(origin, halfWidth))
            .Sample(extent => MatchesAbsoluteClip(extent, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that the rectangular clip shortcut matches winding coverage at transformed subpixel boundaries.</summary>
    /// <param name="cancellationToken">Cancels generating and rendering each clip case.</param>
    [Test]
    public void Render_GeneratedTransformedRectangles_MatchReversedOutline(CancellationToken cancellationToken)
    {
        const int QuarterPixels = 4;
        const int MaximumAngle = 45;
        Gen.Select(
            Gen.Int[0, Width * QuarterPixels],
            Gen.Int[0, Height * QuarterPixels],
            Gen.Int[-MaximumAngle, MaximumAngle],
            static (x, y, rotation) => new TransformedClip(x / (float)QuarterPixels, y / (float)QuarterPixels, rotation))
            .Sample(clip => MatchesReversedOutline(clip, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Compares the clip rectangle with a path that visits its vertices in reverse order.</summary>
    /// <param name="clip">The clip's generated position and rotation.</param>
    /// <param name="cancellationToken">Cancels rendering both clips.</param>
    /// <returns>True when the two rasters agree.</returns>
    private static bool MatchesReversedOutline(TransformedClip clip, CancellationToken cancellationToken)
    {
        const string rectangle = """<rect width="5" height="3"/>""";
        const string outline = """<path d="M0 0 V3 H5 V0 Z"/>""";
        var source = string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg">
              <clipPath id="clip" transform="translate({clip.X} {clip.Y}) rotate({clip.Rotation})">{rectangle}</clipPath>
              <rect width="{Width}" height="{Height}" fill="red" clip-path="url(#clip)"/>
            </svg>
            """);
        var actual = Render(source, cancellationToken);
        var expected = Render(source.Replace(rectangle, outline, StringComparison.Ordinal), cancellationToken);
        return actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Compares rendered pixels against a union of two intervals intersected with a row limit.</summary>
    /// <param name="rectangles">The generated right and left clear regions and row limit.</param>
    /// <param name="cancellationToken">Cancels rendering and comparing pixels.</param>
    /// <returns>True if every pixel matches the generated clipping predicate.</returns>
    private static bool MatchesUnion(ClipRectangles rectangles, CancellationToken cancellationToken)
    {
        var source = string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg">
              <clipPath id="top"><rect width="{Width}" height="{rectangles.TopHeight}"/></clipPath>
              <clipPath id="union" clip-path="url(#top)">
                <rect width="{rectangles.LeftWidth}" height="{Height}"/>
                <rect x="{rectangles.RightStart}" width="{rectangles.RightWidth}" height="{Height}"/>
              </clipPath>
              <rect width="{Width}" height="{Height}" fill="red" clip-path="url(#union)"/>
            </svg>
            """);
        var pixels = Render(source, cancellationToken);
        for (var y = 0; y < Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!MatchesUnionRow(pixels, y, rectangles))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks exact RGBA for one row of a generated union.</summary>
    /// <param name="pixels">The packed rendered image.</param>
    /// <param name="y">The row to compare.</param>
    /// <param name="rectangles">The generated limits.</param>
    /// <returns>True if every pixel in this row matches.</returns>
    private static bool MatchesUnionRow(ReadOnlySpan<byte> pixels, int y, ClipRectangles rectangles)
    {
        var rightEnd = rectangles.RightStart + rectangles.RightWidth;
        for (var x = 0; x < Width; x++)
        {
            var inside = y < rectangles.TopHeight && (x < rectangles.LeftWidth || (x >= rectangles.RightStart && x < rightEnd));
            if (Pixel(pixels, x, y) != (inside ? Red : 0U))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares a normalized clip against an equivalent clip in user coordinates.</summary>
    /// <param name="extent">The object origin and half-width.</param>
    /// <param name="cancellationToken">Cancels rendering either sample.</param>
    /// <returns>True if the two renders are pixel-identical.</returns>
    private static bool MatchesAbsoluteClip(ObjectExtent extent, CancellationToken cancellationToken)
    {
        var normalized = Render(RenderSource(extent, """clipPathUnits="objectBoundingBox" """, """width="50%" height="100%" """), cancellationToken);
        var dimensions = string.Create(CultureInfo.InvariantCulture, $"""x="{extent.Origin}" width="{extent.HalfWidth}" height="{Height}" """);
        var absolute = Render(RenderSource(extent, string.Empty, dimensions), cancellationToken);
        return normalized.AsSpan().SequenceEqual(absolute);
    }

    /// <summary>Creates an SVG document sharing the target geometry between unit systems.</summary>
    /// <param name="extent">The target rectangle's origin and half-width.</param>
    /// <param name="units">The optional clipPathUnits attribute.</param>
    /// <param name="dimensions">The clip rectangle's attributes.</param>
    /// <returns>The complete SVG input.</returns>
    private static string RenderSource(ObjectExtent extent, string units, string dimensions) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg">
              <clipPath id="half" {units}><rect {dimensions}/></clipPath>
              <rect x="{extent.Origin}" width="{extent.HalfWidth + extent.HalfWidth}" height="{Height}" fill="red" clip-path="url(#half)"/>
            </svg>
            """);

    /// <summary>Renders a self-contained SVG into the test viewport.</summary>
    /// <param name="source">The XML text.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The packed RGBA raster.</returns>
    private static byte[] Render(string source, CancellationToken cancellationToken)
    {
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(Encoding.UTF8.GetBytes(source), Size, pixels, cancellationToken);
        return pixels;
    }

    /// <summary>Reads one pixel for exact channel comparisons.</summary>
    /// <param name="pixels">The rendered raster.</param>
    /// <param name="x">The column of the pixel.</param>
    /// <param name="y">The row of the pixel.</param>
    /// <returns>The four channels as a packed integer.</returns>
    private static uint Pixel(ReadOnlySpan<byte> pixels, int x, int y) =>
        BinaryPrimitives.ReadUInt32LittleEndian(pixels[(((y * Width) + x) * sizeof(uint))..]);

    /// <summary>The rectangles in a generated union and intersection.</summary>
    /// <param name="LeftWidth">The width of the left rectangle in the union.</param>
    /// <param name="RightStart">The origin of the right rectangle.</param>
    /// <param name="RightWidth">The width of the right rectangle in the union.</param>
    /// <param name="TopHeight">The height of the rectangle intersecting the union.</param>
    private readonly record struct ClipRectangles(int LeftWidth, int RightStart, int RightWidth, int TopHeight);

    /// <summary>The generated geometry of a target clipped to half its width.</summary>
    /// <param name="Origin">The target's left edge.</param>
    /// <param name="HalfWidth">Half the target's width.</param>
    private readonly record struct ObjectExtent(int Origin, int HalfWidth);

    /// <summary>The translated and rotated test clip.</summary>
    /// <param name="X">The horizontal offset in pixels.</param>
    /// <param name="Y">The vertical offset in pixels.</param>
    /// <param name="Rotation">The rotation angle in degrees.</param>
    private readonly record struct TransformedClip(float X, float Y, int Rotation);
}
