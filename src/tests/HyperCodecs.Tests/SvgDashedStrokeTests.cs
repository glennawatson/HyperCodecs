// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks SVG dash phase, joins, caps and length calibration through the managed renderer.</summary>
public sealed class SvgDashedStrokeTests
{
    /// <summary>The width of the test viewport.</summary>
    private const int Width = 40;

    /// <summary>The viewport and output dimensions.</summary>
    private static readonly ImageSize Size = new(Width, Width);

    /// <summary>Checks odd-list repetition, signed offsets and zero-dash caps against explicitly drawn intervals.</summary>
    /// <param name="cancellationToken">Cancels rendering the generated cases.</param>
    [Test]
    public void Render_GeneratedLineDashes_MatchExplicitSegments(CancellationToken cancellationToken)
    {
        const int Cases = 192;
        const int MaximumDash = 9;
        const int MaximumOffset = 53;
        const int MaximumCount = 6;
        const string Seed = "0N0XIzNsQ0O2";
        var lengths = Gen.Int[0, MaximumDash].Array[1, MaximumCount];
        var caps = Gen.OneOf(Gen.Const("butt"), Gen.Const("round"), Gen.Const("square"));
        Gen.Select(lengths, Gen.Int[-MaximumOffset, MaximumOffset], caps, static (entries, offset, cap) => new LinePattern(entries, offset, cap))
            .Sample(pattern => MatchesExplicit(pattern, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Keeps the endpoint cap when zero-length dashes share its position at a cycle boundary.</summary>
    /// <param name="cap">The projecting cap style.</param>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The end cap check.</returns>
    [Test]
    [Arguments("square")]
    [Arguments("round")]
    public async Task Render_ZeroDashesAtEnd_DoesNotHidePreviousCap(string cap, CancellationToken cancellationToken)
    {
        var dashed = $"""<path d="M4 8 H36" stroke-dasharray="5 0 0 0" stroke-dashoffset="-22" stroke-linecap="{cap}"/>""";
        var solid = $"""<path d="M4 8 H36" stroke-linecap="{cap}"/>""";
        await Assert.That(Render(dashed, cancellationToken).AsSpan().SequenceEqual(Render(solid, cancellationToken))).IsTrue();
    }

    /// <summary>Resets the pattern at every moveto and preserves joins inside a dash.</summary>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Render_ContinuousDashAcrossCorner_PreservesJoinAndRestartsNextSubpath(CancellationToken cancellationToken)
    {
        const string Dashed = """<path d="M4 6 H12 V22 M4 30 H18" stroke-dasharray="12,5" stroke-linejoin="miter"/>""";
        const string Explicit = """<path d="M4 6 H12 V10 M12 15 V22 M4 30 H16" stroke-linejoin="miter"/>""";
        var actual = Render(Dashed, cancellationToken);
        var expected = Render(Explicit, cancellationToken);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Skips a bare moveto but strokes a zero-length drawing command after resetting the inherited offset.</summary>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Render_InitialDashOffsetAndPointSubpaths_PaintsOnlyTheDrawnPoint(CancellationToken cancellationToken)
    {
        const string Actual = """
            <g stroke-dasharray="3 4" stroke-dashoffset="4">
              <path d="M4 8 M15 24 H15" stroke-linecap="round" style="stroke-dashoffset:initial"/>
            </g>
            """;
        const string Explicit = """<path d="M15 24 H15" stroke-linecap="round"/>""";
        await Assert.That(Render(Actual, cancellationToken).AsSpan().SequenceEqual(Render(Explicit, cancellationToken))).IsTrue();
    }

    /// <summary>Checks that a painted closed seam joins without restarting dashes on every edge.</summary>
    /// <param name="gap">The gap length of the closed outline's dash pattern.</param>
    /// <param name="path">The equivalent outline with explicit breaks.</param>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(8, "M13 17 H9 V9 H19 V15")]
    [Arguments(22, "M9 9 H19 V15")]
    public async Task Render_ClosedRectangle_MatchesPathAcrossPaintedAndUnpaintedSeams(int gap, string path, CancellationToken cancellationToken)
    {
        var dashed = string.Create(CultureInfo.InvariantCulture, $"""<rect x="9" y="9" width="10" height="8" stroke-dasharray="16 {gap}"/>""");
        var actual = Render(dashed, cancellationToken);
        var expected = Render($"""<path d="{path}"/>""", cancellationToken);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Resolves percentages against the viewport before calibrating the resulting distances.</summary>
    /// <param name="calibration">The calibration as an attribute or an inline CSS declaration.</param>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments("pathLength=\"16\"")]
    [Arguments("pathLength=\"32\" style=\"path-length: 16px\"")]
    public async Task Render_PathLengthAndViewportPercentages_CalibratesResolvedLengths(string calibration, CancellationToken cancellationToken)
    {
        var calibrated = $"""<line x1="4" y1="8" x2="36" y2="8" {calibration} stroke-dasharray="4,10%" stroke-dashoffset="2"/>""";
        const string Explicit = """<path d="M4 8 H8 M16 8 H24 M32 8 H36"/>""";
        await Assert.That(Render(calibrated, cancellationToken).AsSpan().SequenceEqual(Render(Explicit, cancellationToken))).IsTrue();
    }

    /// <summary>Treats zero author length as infinite scaling without replacing a zero-length dash with infinity.</summary>
    /// <param name="pattern">The dash and offset attributes.</param>
    /// <param name="expectedPath">The equivalent undashed result.</param>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments("stroke-dasharray=\"4 5\"", "M4 8 H36")]
    [Arguments("stroke-dasharray=\"0 5\"", "M4 8 H4")]
    [Arguments("stroke-dasharray=\"4 5\" stroke-dashoffset=\"5\"", "")]
    public async Task Render_ZeroPathLength_PaintsTheLimitingInitialDash(string pattern, string expectedPath, CancellationToken cancellationToken)
    {
        var actual = $"""<path d="M4 8 H36" pathLength="0" stroke-linecap="round" {pattern}/>""";
        var expected = $"""<path d="{expectedPath}" stroke-linecap="round"/>""";
        await Assert.That(Render(actual, cancellationToken).AsSpan().SequenceEqual(Render(expected, cancellationToken))).IsTrue();
    }

    /// <summary>Inherits the dash array, applies inline CSS, ignores invalid lists and supports solid resets.</summary>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Render_DashStyleCascade_PreservesTheLastValidDeclaration(CancellationToken cancellationToken)
    {
        const string Actual = """
            <g stroke-dasharray="2 2">
              <path d="M4 8 H16" stroke-dasharray="-1 2" style="stroke-dasharray: 4 2; stroke-dasharray: 4,2,"/>
              <path d="M4 16 H16" stroke-dasharray="0 0"/>
              <path d="M4 24 H16" stroke-dasharray="none"/>
            </g>
            """;
        const string Explicit = """<path d="M4 8 H8 M10 8 H14 M4 16 H16 M4 24 H16"/>""";
        await Assert.That(Render(Actual, cancellationToken).AsSpan().SequenceEqual(Render(Explicit, cancellationToken))).IsTrue();
    }

    /// <summary>Samples far more dashes than there are pixels without expanding the full path.</summary>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Render_ThousandsOfPeriodsPerPixel_DoesNotExpandOutline(CancellationToken cancellationToken)
    {
        const string Dashed = """<path d="M-1000000 8 H1000000" stroke-linecap="round" stroke-dasharray="0 0.0001"/>""";
        const string Solid = """<path d="M-1000000 8 H1000000" stroke-linecap="round"/>""";
        await Assert.That(Render(Dashed, cancellationToken).AsSpan().SequenceEqual(Render(Solid, cancellationToken))).IsTrue();
    }

    /// <summary>Exercises long arrays and wide scanlines that exceed the inline scratch.</summary>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Render_WideRowWithLongDashArray_MatchesOnePeriod(CancellationToken cancellationToken)
    {
        const int CanvasWidth = 768;
        const int Height = 8;
        const int Repeats = 40;
        const string Pattern = "3 4 ";
        var size = new ImageSize(CanvasWidth, Height);
        var source = string.Create(CultureInfo.InvariantCulture, $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {CanvasWidth} {Height}">
              <path d="M4 4 H760" fill="none" stroke="black" stroke-width="2" stroke-dasharray="{Pattern}"/>
            </svg>
            """);
        var repeated = string.Concat(Enumerable.Repeat(Pattern, Repeats));
        var longPattern = source.Replace(Pattern, repeated, StringComparison.Ordinal);
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(Encoding.UTF8.GetBytes(source), size, expected, cancellationToken);
        SvgRenderer.Render(Encoding.UTF8.GetBytes(longPattern), size, actual, cancellationToken);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Renders a generated horizontal line and independently expands the specified dash intervals.</summary>
    /// <param name="pattern">The generated stroke settings.</param>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>Whether the two sample masks match.</returns>
    private static bool MatchesExplicit(LinePattern pattern, CancellationToken cancellationToken)
    {
        const string Line = "M4 8 H36";
        var array = string.Join(' ', pattern.Lengths);
        var actual = string.Create(CultureInfo.InvariantCulture, $"<path d=\"{Line}\" stroke-dasharray=\"{array}\" stroke-dashoffset=\"{pattern.Offset}\" stroke-linecap=\"{pattern.Cap}\"/>");
        var intervals = pattern.Lengths.Sum() == 0 ? Line : Expand(pattern.Lengths, pattern.Offset);
        var expected = $"<path d=\"{intervals}\" stroke-linecap=\"{pattern.Cap}\"/>";
        return Render(actual, cancellationToken).AsSpan().SequenceEqual(Render(expected, cancellationToken));
    }

    /// <summary>Expands whole dash cycles from left to right and clips them to the open line.</summary>
    /// <param name="lengths">The declared dash and gap lengths.</param>
    /// <param name="offset">The signed offset into the repeating pattern.</param>
    /// <returns>The explicit draw commands for the visible dashes.</returns>
    private static string Expand(int[] lengths, int offset)
    {
        const int Start = 4;
        const int End = 36;
        const int Y = 8;
        const int Pair = 2;
        var repeated = (lengths.Length & 1) == 0 ? lengths : [.. lengths, .. lengths];
        var cycle = repeated.Sum();
        var distance = Start - (((offset % cycle) + cycle) % cycle);
        var output = new StringBuilder();
        while (distance < End)
        {
            for (var i = 0; i < repeated.Length && distance < End; i += Pair)
            {
                var end = distance + repeated[i];
                if (end >= Start)
                {
                    _ = output.Append(CultureInfo.InvariantCulture, $"M{Math.Max(distance, Start)} {Y} H{Math.Min(end, End)} ");
                }

                distance = end + repeated[i + 1];
            }
        }

        return output.ToString();
    }

    /// <summary>Renders a synthetic fragment against transparent pixels.</summary>
    /// <param name="fragment">The graphic with its own dash declaration.</param>
    /// <param name="cancellationToken">Cancels the raster work.</param>
    /// <returns>The rendered native RGBA bytes.</returns>
    private static byte[] Render(string fragment, CancellationToken cancellationToken)
    {
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        var source = string.Create(
            CultureInfo.InvariantCulture,
            $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {Width} {Width}" fill="none" stroke="black" stroke-width="2">{fragment}</svg>""");
        SvgRenderer.Render(Encoding.UTF8.GetBytes(source), Size, pixels, cancellationToken);
        return pixels;
    }

    /// <summary>The input to a generated line-dashing test.</summary>
    /// <param name="Lengths">The unexpanded dash and gap array.</param>
    /// <param name="Offset">The signed phase offset.</param>
    /// <param name="Cap">The endpoint geometry.</param>
    private readonly record struct LinePattern(int[] Lengths, int Offset, string Cap)
    {
        /// <inheritdoc />
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{string.Join(' ', Lengths)}; offset {Offset}; {Cap}");
    }
}
