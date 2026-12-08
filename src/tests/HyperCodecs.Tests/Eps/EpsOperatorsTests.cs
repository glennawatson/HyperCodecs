// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Eps.EpsTestFile;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks every drawing operator the renderer accepts and the ones it refuses.</summary>
public sealed class EpsOperatorsTests
{
    /// <summary>The side of the canvas in pixels.</summary>
    private const int Side = 10;

    /// <summary>The mid-gray pixel that 0.5 gray rounds to.</summary>
    private const uint Gray = 0xFF808080;

    /// <summary>The pixel for red 1, green 0 and blue 0.5 after clamping.</summary>
    private const uint ClampedColor = 0xFF8000FF;

    /// <summary>The number of operands that overflows the operand stack.</summary>
    private const int Overflow = 65;

    /// <summary>The number of saved states that overflows the graphics stack.</summary>
    private const int SaveOverflow = 65;

    /// <summary>Refuses names that start like an operator but are not one.</summary>
    /// <param name="command">The unknown command.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("cx")]
    [Arguments("closepat")]
    [Arguments("ex")]
    [Arguments("eofillx")]
    [Arguments("fx")]
    [Arguments("gx")]
    [Arguments("gsavex")]
    [Arguments("rx")]
    [Arguments("rotatex")]
    [Arguments("sx")]
    [Arguments("setx")]
    [Arguments("setgrayx")]
    [Arguments("tx")]
    [Arguments("zebra")]
    [Arguments("(")]
    [Arguments("/name")]
    public async Task Render_UnknownOperator_ThrowsNotSupported(string command, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, command);

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Fills a closed path of lines.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_FilledPath_PaintsTheInterior(CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, "2 2 moveto 8 2 lineto 8 8 lineto 2 8 lineto closepath fill");

        var pixels = Render(source, Side, Side, cancellationToken);

        await Assert.That(At(pixels, Side, 0x05, 0x05)).IsEqualTo(Black);
        await Assert.That(At(pixels, Side, 1, 0x05)).IsEqualTo(0U);
        await Assert.That(Painted(pixels)).IsEqualTo(0x24);
    }

    /// <summary>Leaves a hole where two same-direction squares overlap under the even-odd rule.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_EvenOddFill_LeavesTheInnerSquareEmpty(CancellationToken cancellationToken)
    {
        const string Squares = "0 0 moveto 10 0 lineto 10 10 lineto 0 10 lineto closepath 3 3 moveto 7 3 lineto 7 7 lineto 3 7 lineto closepath";
        var even = Render(Artwork(Side, Side, Squares, "eofill"), Side, Side, cancellationToken);
        var winding = Render(Artwork(Side, Side, Squares, "fill"), Side, Side, cancellationToken);

        await Assert.That(At(even, Side, 0x05, 0x05)).IsEqualTo(0U);
        await Assert.That(At(even, Side, 1, 1)).IsEqualTo(Black);
        await Assert.That(At(winding, Side, 0x05, 0x05)).IsEqualTo(Black);
    }

    /// <summary>Throws away the path so that a later paint has nothing to draw.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_NewPath_DiscardsTheCurrentPath(CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, "closepath 0 0 moveto 10 0 lineto 10 10 lineto newpath fill stroke");

        await Assert.That(Painted(Render(source, Side, Side, cancellationToken))).IsEqualTo(0);
    }

    /// <summary>Draws relative lines and a relative move.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RelativePath_MatchesTheAbsolutePath(CancellationToken cancellationToken)
    {
        var absolute = Render(Artwork(Side, Side, "2 2 moveto 8 2 lineto 8 8 lineto 2 8 lineto closepath fill"), Side, Side, cancellationToken);
        var relative = Render(Artwork(Side, Side, "1 1 moveto 1 1 rmoveto 6 0 rlineto 0 6 rlineto -6 0 rlineto closepath fill"), Side, Side, cancellationToken);

        await Assert.That(relative).IsEquivalentTo(absolute);
    }

    /// <summary>Draws a cubic curve with absolute and relative control points.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CubicCurve_RelativeMatchesAbsolute(CancellationToken cancellationToken)
    {
        var absolute = Render(Artwork(Side, Side, "0 0 moveto 0 10 10 10 10 0 curveto closepath fill"), Side, Side, cancellationToken);
        var relative = Render(Artwork(Side, Side, "0 0 moveto 0 10 10 10 10 0 rcurveto closepath fill"), Side, Side, cancellationToken);

        await Assert.That(At(absolute, Side, 0x05, 0x07)).IsEqualTo(Black);
        await Assert.That(At(absolute, Side, 0, 0)).IsEqualTo(0U);
        await Assert.That(relative).IsEquivalentTo(absolute);
    }

    /// <summary>Fills and strokes rectangles without a path.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Rectangles_FillAndStroke(CancellationToken cancellationToken)
    {
        var filled = Render(Artwork(Side, Side, "2 2 4 4 rectfill"), Side, Side, cancellationToken);
        var stroked = Render(Artwork(Side, Side, "2 setlinewidth 2 2 6 6 rectstroke"), Side, Side, cancellationToken);

        await Assert.That(At(filled, Side, 0x04, 0x05)).IsEqualTo(Black);
        await Assert.That(Painted(filled)).IsEqualTo(0x10);
        await Assert.That(At(stroked, Side, 0x02, 0x05)).IsEqualTo(Black);
        await Assert.That(At(stroked, Side, 0x05, 0x05)).IsEqualTo(0U);
    }

    /// <summary>Skips a filled rectangle that has no width or no height.</summary>
    /// <param name="command">The degenerate rectangle command.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("2 2 0 4 rectfill")]
    [Arguments("2 2 4 0 rectfill")]
    public async Task Render_FilledRectangleWithoutArea_PaintsNothing(string command, CancellationToken cancellationToken) =>
        await Assert.That(Painted(Render(Artwork(Side, Side, command), Side, Side, cancellationToken))).IsEqualTo(0);

    /// <summary>Applies translation, scale and rotation in user space.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Transforms_MoveTheDrawing(CancellationToken cancellationToken)
    {
        var rotated = Render(Artwork(Side, Side, "10 0 translate 90 rotate 0 0 4 4 rectfill"), Side, Side, cancellationToken);
        var scaled = Render(Artwork(Side, Side, "2 3 scale 1 1 2 2 rectfill"), Side, Side, cancellationToken);

        await Assert.That(At(rotated, Side, 0x08, 0x07)).IsEqualTo(Black);
        await Assert.That(At(rotated, Side, 0x02, 0x07)).IsEqualTo(0U);
        await Assert.That(At(scaled, Side, 0x03, 0x04)).IsEqualTo(Black);
        await Assert.That(At(scaled, Side, 0x07, 0x04)).IsEqualTo(0U);
    }

    /// <summary>Sets gray and clamped color, and ignores showpage.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Colors_SetThePaint(CancellationToken cancellationToken)
    {
        var gray = Render(Artwork(Side, Side, "0.5 setgray 0 0 10 10 rectfill showpage"), Side, Side, cancellationToken);
        var clamped = Render(Artwork(Side, Side, "2 -1 0.5 setrgbcolor 0 0 10 10 rectfill"), Side, Side, cancellationToken);

        await Assert.That(At(gray, Side, 0x05, 0x05)).IsEqualTo(Gray);
        await Assert.That(At(clamped, Side, 0x05, 0x05)).IsEqualTo(ClampedColor);
    }

    /// <summary>Refuses operators that lack operands or a current point.</summary>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("setgray")]
    [Arguments("1 moveto")]
    [Arguments("1 2 3 setrgbcolor setrgbcolor")]
    [Arguments("lineto")]
    [Arguments("1 1 lineto")]
    [Arguments("1 1 rmoveto")]
    [Arguments("1 1 rlineto")]
    [Arguments("0 0 0 0 0 0 curveto")]
    [Arguments("0 0 0 0 0 0 rcurveto")]
    [Arguments("grestore")]
    [Arguments("gsave grestore grestore")]
    public async Task Render_MissingOperandOrPoint_ThrowsInvalidData(string command, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, command);

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses an operand stack or graphics stack that grows too large.</summary>
    /// <param name="command">The repeated command.</param>
    /// <param name="count">How many times it repeats.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("1", Overflow)]
    [Arguments("gsave", SaveOverflow)]
    public async Task Render_StackOverflow_ThrowsNotSupported(string command, int count, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, string.Join(' ', Enumerable.Repeat(command, count)));

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<NotSupportedException>();
    }
}
