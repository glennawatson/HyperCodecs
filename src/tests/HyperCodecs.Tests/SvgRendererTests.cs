// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests;

/// <summary>Checks SVG viewports and references through the public renderer.</summary>
public sealed class SvgRendererTests
{
    /// <summary>Opaque red in packed little-endian RGBA.</summary>
    private const uint Red = 0xFF0000FF;

    /// <summary>Opaque blue in packed little-endian RGBA.</summary>
    private const uint Blue = 0xFFFF0000;

    /// <summary>Red with half coverage in straight-alpha RGBA.</summary>
    private const uint HalfRed = 0x800000FF;

    /// <summary>Blue at half opacity in straight-alpha RGBA.</summary>
    private const uint HalfBlue = 0x80FF0000;

    /// <summary>Red with three of four samples covered.</summary>
    private const uint ThreeQuarterRed = 0xBF0000FF;

    /// <summary>The renderer's maximum active reference depth.</summary>
    private const int ReferenceLimit = 32;

    /// <summary>The number of deterministic mutations in the path fuzz test.</summary>
    private const int FuzzCases = 128;

    /// <summary>The fixed seed for repeatable malformed-path inputs.</summary>
    private const int FuzzSeed = 0x534756;

    /// <summary>The raster viewport used by the samples.</summary>
    private static readonly ImageSize Size = new(12, 8);

    /// <summary>Checks SVG 1.1 and SVG 2 references, including precedence over XLink.</summary>
    /// <param name="attributes">The href attributes on the use element.</param>
    /// <param name="expected">The pixel resolved through those attributes.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("link:href=\"#red\"", Red)]
    [Arguments("href=\"#red\"", Red)]
    [Arguments("href=\"#blue\" link:href=\"#red\"", Blue)]
    [Arguments("href=\"https://example.invalid/image.svg#red\" link:href=\"#red\"", 0U)]
    public async Task Render_UseReference_RespectsHrefNamespace(string attributes, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:link="http://www.w3.org/1999/xlink">
              <defs>
                <rect id="red" width="4" height="4" fill="red"/>
                <rect id="blue" width="4" height="4" fill="blue"/>
              </defs>
              <use x="4" y="2" {attributes}/>
            </svg>
            """,
            cancellationToken);

        const int left = 4;
        const int top = 2;
        await Assert.That(Pixel(pixels, left, top)).IsEqualTo(expected);
        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(0U);
    }

    /// <summary>Checks that a namespace prefix does not change the SVG vocabulary.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_PrefixedElements_UsesSvgNamespace(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <s:svg xmlns:s="http://www.w3.org/2000/svg" xmlns:x="urn:unrelated">
              <s:rect width="6" height="4" fill="red"/>
              <x:rect width="6" height="4" fill="blue"/>
            </s:svg>
            """,
            cancellationToken);

        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Red);
    }

    /// <summary>Checks fixed CSS colours and inheritance when the paint value is invalid.</summary>
    /// <param name="paint">The paint declaration.</param>
    /// <param name="expected">The expected pixel, including red when the declaration is invalid.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("GREEN", 0xFF008000U)]
    [Arguments("Grey", 0xFF808080U)]
    [Arguments("darkslategrey", 0xFF4F4F2FU)]
    [Arguments("LightGoldenRodYellow", 0xFFD2FAFAU)]
    [Arguments("RebeccaPurple", 0xFF993366U)]
    [Arguments("RGB(102 51 153)", 0xFF993366U)]
    [Arguments("RgBa(102,51,153,0.5)", 0x80993366U)]
    [Arguments("#abc", 0xFFCCBBAAU)]
    [Arguments("#abcd", 0xDDCCBBAAU)]
    [Arguments("#123456", 0xFF563412U)]
    [Arguments("#12345678", 0x78563412U)]
    [Arguments("transparent", 0U)]
    [Arguments("LightGoldenRodYellowx", Red)]
    [Arguments("ActiveBorder", Red)]
    [Arguments("blac&#x212A;", Red)]
    [Arguments("bl", Red)]
    [Arguments("not-a-colour", Red)]
    [Arguments("#xyz", Red)]
    [Arguments("#ab", Red)]
    [Arguments("lime)", Red)]
    [Arguments("invalid(1 2 3)", Red)]
    [Arguments("rgb(1 2)", Red)]
    [Arguments("rgb(1 2 3 0.5 4)", Red)]
    [Arguments("url( '#unresolved' ) currentColor", 0xFF000000U)]
    [Arguments("url( '#unresolved' ) #abc", 0xFFCCBBAAU)]
    [Arguments("url(#) #abc", 0xFFCCBBAAU)]
    [Arguments("url(external.svg#paint) #abc", 0xFFCCBBAAU)]
    [Arguments("url('#unresolved'", Red)]
    public async Task Render_SolidPaint_UsesCssValues(string paint, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(
            $"""
            <svg xmlns="http://www.w3.org/2000/svg" fill="red">
              <rect width="4" height="4" style="fill:{paint}"/>
            </svg>
            """,
            cancellationToken);

        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(expected);
    }

    /// <summary>Resolves an inherited gradient with a Unicode ID and an inline fallback.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task Render_InlineGradientWithUnicodeIdentifier_InheritsReference(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <defs>
                <linearGradient id="色"><stop stop-color="red"/><stop offset="1" stop-color="red"/></linearGradient>
              </defs>
              <g style="stroke-width:0; fill: url( '#色' ) blue ; opacity:1">
                <rect width="4" height="4"/>
              </g>
            </svg>
            """,
            cancellationToken);

        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Red);
    }

    /// <summary>Fuzzes ASCII casing and rejects a non-ASCII lookalike in a colour keyword.</summary>
    [Test]
    public void ReadNamedPaint_FuzzesCaseAndNonAsciiInput()
    {
        const string Keyword = "lightgoldenrodyellow";
        const int KeywordLength = 20;
        const int Cases = 256;
        Gen.Int[0, (1 << KeywordLength) - 1].Sample(
            static mask =>
            {
                Span<char> name = stackalloc char[KeywordLength];
                for (var index = 0; index < name.Length; index++)
                {
                    name[index] = (mask & (1 << index)) == 0 ? Keyword[index] : char.ToUpperInvariant(Keyword[index]);
                }

                const byte RedAndGreen = 250;
                const byte BlueChannel = 210;
                var valid = SvgColor.TryRead(name, out var color) && color == new SvgColor(RedAndGreen, RedAndGreen, BlueChannel, byte.MaxValue);
                name[0] = '\u2113';
                return valid && !SvgColor.TryRead(name, out _);
            },
            iter: Cases,
            threads: 1);
    }

    /// <summary>Fuzzes sharp rectangles against equivalent paths under affine transforms.</summary>
    /// <param name="paint">The fill, stroke and clip declarations applied to both shapes.</param>
    /// <param name="cancellationToken">Cancels rendering the two shapes.</param>
    [Test]
    [Arguments("fill=\"red\"")]
    [Arguments("fill=\"red\" fill-opacity=\".5\" stroke=\"blue\" stroke-width=\".75\" stroke-linejoin=\"round\"")]
    [Arguments("fill=\"none\" stroke=\"blue\" stroke-width=\"5\" stroke-linejoin=\"bevel\"")]
    [Arguments("fill=\"red\" stroke=\"blue\" stroke-width=\"1e-20\" stroke-linejoin=\"round\"")]
    [Arguments("fill=\"url(#paint)\" stroke=\"url(#paint)\" stroke-width=\".5\" clip-path=\"url(#left)\"")]
    public void Render_RectangleMatchesPathUnderAffineTransforms(string paint, CancellationToken cancellationToken)
    {
        const int MaximumAngle = 45;
        const int QuarterPixels = 4;
        const int Cases = 128;
        Gen.Select(
                Gen.Int[0, Size.Width * QuarterPixels],
                Gen.Int[0, Size.Height * QuarterPixels],
                Gen.Int[-MaximumAngle, MaximumAngle],
                Gen.Bool,
                static (x, y, angle, reflected) => new RectangleTransform(x / (float)QuarterPixels, y / (float)QuarterPixels, angle, reflected ? -1 : 1))
            .Sample(transform => MatchesRectanglePath(paint, transform, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Checks that basic geometry fills or strokes a known interior sample without painting outside its extent.</summary>
    /// <param name="shape">The graphic to paint in isolation.</param>
    /// <param name="cancellationToken">Cancels parsing and rendering.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("""<circle cx="3.5" cy="3.5" r="2" fill="red"/>""")]
    [Arguments("""<ellipse cx="3.5" cy="3.5" rx="2" ry="1" fill="red"/>""")]
    [Arguments("""<polygon points="1,1 6,1 6,6 1,6" fill="red"/>""")]
    [Arguments("""<line x1="1" y1="3.5" x2="6" y2="3.5" stroke="red"/>""")]
    [Arguments("""<line x1="3.5" y1="3.5" x2="3.5" y2="3.5" stroke="red" stroke-width="2" stroke-linecap="round"/>""")]
    [Arguments("""<polyline points="1,3.5 5,3.5 6,5" fill="none" stroke="red"/>""")]
    public async Task Render_BasicShapes_UseTheirGeometry(string shape, CancellationToken cancellationToken)
    {
        var pixels = Render($"""<svg xmlns="http://www.w3.org/2000/svg">{shape}</svg>""", cancellationToken);
        const int Interior = 3;
        await Assert.That(Pixel(pixels, Interior, Interior)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(0U);
    }

    /// <summary>Checks radius coupling and clamping against a partially covered corner sample.</summary>
    /// <param name="radii">The SVG radius declarations.</param>
    /// <param name="cancellationToken">Cancels parsing and rendering.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("rx=\"2\"")]
    [Arguments("ry=\"2\"")]
    [Arguments("rx=\"100\" ry=\"100\"")]
    public async Task Render_RoundedRectangles_OnlyPartlyCoverCorner(string radii, CancellationToken cancellationToken)
    {
        var pixels = Render(
            $"""
            <svg xmlns="http://www.w3.org/2000/svg">
              <rect x="1" y="1" width="5" height="5" fill="red" {radii}/>
            </svg>
            """,
            cancellationToken);

        const uint QuarterRed = 0x400000FF;
        const int Interior = 3;
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(QuarterRed);
        await Assert.That(Pixel(pixels, Interior, Interior)).IsEqualTo(Red);
    }

    /// <summary>Checks that degenerate or unpainted graphics leave the destination unchanged.</summary>
    /// <param name="shape">The SVG geometry that cannot paint the viewport.</param>
    /// <param name="cancellationToken">Cancels parsing and rendering.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("""<rect width="0" height="4" stroke="red"/>""")]
    [Arguments("""<rect width="4" height="0" stroke="red"/>""")]
    [Arguments("""<rect width="4" height="1e-45"/>""")]
    [Arguments("""<rect width="4" height="4" fill="none" stroke="red" stroke-width="0"/>""")]
    [Arguments("""<rect width="4" height="4" transform="scale(0)"/>""")]
    public async Task Render_DegenerateShapes_PreserveTransparentCanvas(string shape, CancellationToken cancellationToken)
    {
        var pixels = Render($"""<svg xmlns="http://www.w3.org/2000/svg">{shape}</svg>""", cancellationToken);
        await Assert.That(!pixels.AsSpan().ContainsAnyExcept((byte)0)).IsTrue();
    }

    /// <summary>Checks that nested viewports apply their own view box and clip its slice.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_NestedViewport_ClipsSlice(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <svg x="4" y="2" width="6" height="4" viewBox="0 0 2 4" preserveAspectRatio="xMidYMid slice">
                <rect width="2" height="4" fill="red"/>
                <rect y="2" width="2" height="2" fill="blue"/>
              </svg>
            </svg>
            """,
            cancellationToken);

        const int left = 4;
        const int top = 2;
        const int bottom = 5;
        await Assert.That(Pixel(pixels, left, top)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, left, bottom)).IsEqualTo(Blue);
        await Assert.That(Pixel(pixels, left, top - 1)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, left, bottom + 1)).IsEqualTo(0U);
    }

    /// <summary>Checks that the winding rules give different results for matching inner and outer contour directions.</summary>
    /// <param name="rule">The fill rule controlling the inner contour.</param>
    /// <param name="inside">The expected colour inside both contours.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("nonzero", Red)]
    [Arguments("evenodd", 0U)]
    public async Task Render_CompoundPath_AppliesFillRule(string rule, uint inside, CancellationToken cancellationToken)
    {
        var pixels = Render(
            $"""
            <svg xmlns="http://www.w3.org/2000/svg">
              <path fill="red" fill-rule="{rule}" d="m0 0 8 0v8h-8z M2,2H6V6H2z"/>
            </svg>
            """,
            cancellationToken);

        const int inner = 3;
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, inner, inner)).IsEqualTo(inside);
    }

    /// <summary>Checks a circle made from two endpoint arcs with compact SVG flags.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ArcPath_UsesFlagsAndEndpoints(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <path fill="blue" d="M2 4 A3 3 0 018 4 A3 3 0 012 4 Z"/>
            </svg>
            """,
            cancellationToken);

        const int centerX = 5;
        const int centerY = 4;
        await Assert.That(Pixel(pixels, centerX, centerY)).IsEqualTo(Blue);
        await Assert.That(Pixel(pixels, centerX, 0)).IsEqualTo(0U);
    }

    /// <summary>Checks that inline geometry overrides presentation attributes and that the transform list is applied right to left.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_InlineGeometryAndTransform_AppliesCssThenMatrix(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <g transform="translate(4 2) scale(2)" color="red">
                <rect x="0" y="1" width="1" height="1" fill="blue" style="x:1px; fill:currentColor"/>
              </g>
            </svg>
            """,
            cancellationToken);

        const int originX = 6;
        const int originY = 4;
        await Assert.That(Pixel(pixels, originX, originY)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, originX - 1, originY)).IsEqualTo(0U);
    }

    /// <summary>Checks that partially covered samples retain straight RGB channels.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_HalfCoveredPixel_UsesStraightAlpha(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <rect width=".5" height="1" fill="rgb(100% 0% 0%)"/>
            </svg>
            """,
            cancellationToken);

        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(HalfRed);
        await Assert.That(Pixel(pixels, 1, 0)).IsEqualTo(0U);
    }

    /// <summary>Checks that a symbol uses its instance dimensions and inherits paint through the use element.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_SymbolInstance_MapsViewportAndInheritsPaint(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <symbol id="shape" viewBox="0 0 2 2"><rect width="2" height="2"/></symbol>
              <use href="#shape" x="4" y="2" width="6" height="4" fill="red"/>
            </svg>
            """,
            cancellationToken);

        const int left = 5;
        const int top = 2;
        await Assert.That(Pixel(pixels, left, top)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, left - 1, top)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(0U);
    }

    /// <summary>Checks that a reference to an ancestor renders no extra copy.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CircularUse_SkipsTheInstance(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <g id="group">
                <rect width="2" height="2" fill="blue"/>
                <use href="#group" x="4"/>
              </g>
            </svg>
            """,
            cancellationToken);

        const int referencedLeft = 4;
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Blue);
        await Assert.That(Pixel(pixels, referencedLeft, 1)).IsEqualTo(0U);
    }

    /// <summary>Checks that sibling instances can each use the full reference depth.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ReferenceChainAtLimit_ReleasesSlotsForNextInstance(CancellationToken cancellationToken)
    {
        var pixels = Render(ReferenceChain(ReferenceLimit), cancellationToken);
        const int secondInstance = 4;
        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, secondInstance, 0)).IsEqualTo(Red);
    }

    /// <summary>Checks that the reference depth limit is enforced before entering another instance.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ReferenceChainBeyondLimit_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var document = ReferenceChain(ReferenceLimit + 1);
        await Assert.That(() => Render(document, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a gradient inherits stops and applies its affine transform in bounding-box coordinates.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_LinearGradientTemplate_InheritsStops(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <defs>
                <linearGradient id="stops">
                  <stop stop-color="red" offset="50%"/>
                  <stop stop-color="blue" offset="50%"/>
                </linearGradient>
                <linearGradient id="paint" href="#stops" gradientTransform="translate(.25 0)"/>
              </defs>
              <rect width="8" height="4" fill="url(#paint)"/>
            </svg>
            """,
            cancellationToken);

        const int split = 6;
        await Assert.That(Pixel(pixels, split - 1, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, split, 1)).IsEqualTo(Blue);
    }

    /// <summary>Checks radial stops on the inner and outer sides of a hard colour boundary.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RadialGradient_SamplesDistance(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <radialGradient id="paint">
                <stop stop-color="red" offset=".5"/>
                <stop stop-color="blue" offset=".5"/>
              </radialGradient>
              <rect width="8" height="8" fill="url(#paint)"/>
            </svg>
            """,
            cancellationToken);

        const int center = 4;
        await Assert.That(Pixel(pixels, center, center)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Blue);
    }

    /// <summary>Checks that overlapping children are composed before group opacity is applied.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_TranslucentGroup_CompositesOnce(CancellationToken cancellationToken)
    {
        var pixels = Render(
            """
            <svg xmlns="http://www.w3.org/2000/svg">
              <g opacity=".5">
                <rect width="6" height="4" fill="red"/>
                <rect x="2" width="6" height="4" fill="blue"/>
              </g>
            </svg>
            """,
            cancellationToken);

        const int overlap = 4;
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(HalfRed);
        await Assert.That(Pixel(pixels, overlap, 1)).IsEqualTo(HalfBlue);
    }

    /// <summary>Checks the outer corner of a right-angle stroke joint.</summary>
    /// <param name="join">The SVG stroke join keyword.</param>
    /// <param name="miterLimit">The maximum permitted miter ratio.</param>
    /// <param name="expected">The corner pixel predicted from the four coverage samples.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("miter", "4", Red)]
    [Arguments("miter", "1", ThreeQuarterRed)]
    [Arguments("bevel", "4", ThreeQuarterRed)]
    public async Task Render_StrokeJoin_UsesJoinAndLimit(string join, string miterLimit, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(
            $"""
            <svg xmlns="http://www.w3.org/2000/svg">
              <path d="M3 6 V3 H6" fill="none" stroke="red" stroke-width="2" stroke-linejoin="{join}" stroke-miterlimit="{miterLimit}"/>
            </svg>
            """,
            cancellationToken);

        const int corner = 2;
        await Assert.That(Pixel(pixels, corner, corner)).IsEqualTo(expected);
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(0U);
    }

    /// <summary>Checks that malformed paths fail predictably or produce repeatable pixels.</summary>
    /// <param name="cancellationToken">Cancels fuzzing and rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_MutatedPath_IsDeterministic(CancellationToken cancellationToken)
    {
        const string path = "M 1 1 C 2 0 4 0 7 2 Q 6 5 4 6 A 2 2 0 0 1 1 4 Z";
        const string mutations = "MLHVCSQTAZmlhvcsqtaz0189eE+-,. \t";
        var random = new SeededRandom(FuzzSeed);
        var first = new byte[Size.RedGreenBlueAlphaByteCount];
        var second = new byte[Size.RedGreenBlueAlphaByteCount];
        Span<char> replacement = stackalloc char[1];
        var consistent = true;
        for (var index = 0; index < FuzzCases; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var position = random.Next(path.Length);
            replacement[0] = mutations[random.Next(mutations.Length)];
            var sample = string.Concat(path.AsSpan(0, position), replacement, path.AsSpan(position + 1));
            var source = Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg"><path d="{sample}"/></svg>""");
            var accepted = TryRender(source, first, cancellationToken);
            var repeated = TryRender(source, second, cancellationToken);
            consistent &= accepted == repeated && (!accepted || first.AsSpan().SequenceEqual(second));
        }

        await Assert.That(consistent).IsTrue();
    }

    /// <summary>Checks that a varied placement produces the same pixels for both representations.</summary>
    /// <param name="paint">The graphic's presentation attributes.</param>
    /// <param name="transform">The translation, rotation and reflection.</param>
    /// <param name="cancellationToken">Cancels either render.</param>
    /// <returns>Whether both rasters match.</returns>
    private static bool MatchesRectanglePath(string paint, RectangleTransform transform, CancellationToken cancellationToken)
    {
        const string Rectangle = "rect x=\".25\" y=\".25\" width=\"5\" height=\"3\"";
        const string Outline = "path d=\"M.25 .25 h5 v3 h-5 Z\"";
        var source = string.Create(
            CultureInfo.InvariantCulture,
            $"""
            <svg xmlns="http://www.w3.org/2000/svg">
              <defs>
                <linearGradient id="paint"><stop stop-color="yellow"/><stop offset="1" stop-color="blue"/></linearGradient>
                <clipPath id="left" clipPathUnits="objectBoundingBox"><rect width=".65" height="1"/></clipPath>
              </defs>
              <rect width="12" height="8" fill="#234"/>
              <{Rectangle} transform="translate({transform.X} {transform.Y}) rotate({transform.Angle}) scale({transform.HorizontalScale} 1)" {paint}/>
            </svg>
            """);
        var actual = Render(source, cancellationToken);
        var expected = Render(source.Replace(Rectangle, Outline, StringComparison.Ordinal), cancellationToken);
        return actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Builds a chain of sibling definitions referenced twice by the root.</summary>
    /// <param name="depth">The number of referenced definitions.</param>
    /// <returns>The SVG source.</returns>
    private static string ReferenceChain(int depth)
    {
        var document = new StringBuilder("""<svg xmlns="http://www.w3.org/2000/svg"><defs>""");
        for (var index = 1; index < depth; index++)
        {
            _ = document.Append(CultureInfo.InvariantCulture, $"""<use id="r{index}" href="#r{index + 1}"/>""");
        }

        _ = document.Append(CultureInfo.InvariantCulture, $"""<rect id="r{depth}" width="1" height="1" fill="red"/>""");
        _ = document.Append("""</defs><use href="#r1"/><use href="#r1" x="4"/></svg>""");
        return document.ToString();
    }

    /// <summary>Renders one XML sample into the test viewport.</summary>
    /// <param name="source">The SVG sample.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The straight-alpha pixel bytes.</returns>
    private static byte[] Render(string source, CancellationToken cancellationToken)
    {
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(Encoding.UTF8.GetBytes(source), Size, pixels, cancellationToken);
        return pixels;
    }

    /// <summary>Reads one pixel for exact channel comparison.</summary>
    /// <param name="pixels">The raster returned by the renderer.</param>
    /// <param name="x">The pixel column.</param>
    /// <param name="y">The pixel row.</param>
    /// <returns>The channels as a packed little-endian integer.</returns>
    private static uint Pixel(ReadOnlySpan<byte> pixels, int x, int y) =>
        BinaryPrimitives.ReadUInt32LittleEndian(pixels[(((y * Size.Width) + x) * sizeof(uint))..]);

    /// <summary>Distinguishes invalid markup from an unexpected decoder failure.</summary>
    /// <param name="source">The encoded mutation case.</param>
    /// <param name="pixels">The output buffer for successful cases.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>True if the renderer accepted the document.</returns>
    private static bool TryRender(ReadOnlyMemory<byte> source, Span<byte> pixels, CancellationToken cancellationToken)
    {
        try
        {
            SvgRenderer.Render(source, Size, pixels, cancellationToken);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>The generated affine parameters for a rectangle and its equivalent path.</summary>
    /// <param name="X">The horizontal offset.</param>
    /// <param name="Y">The vertical offset.</param>
    /// <param name="Angle">The rotation in degrees.</param>
    /// <param name="HorizontalScale">The horizontal direction, which can be reflected.</param>
    private readonly record struct RectangleTransform(float X, float Y, int Angle, int HorizontalScale);
}
