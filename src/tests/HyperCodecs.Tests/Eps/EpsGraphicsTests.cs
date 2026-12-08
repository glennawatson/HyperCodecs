// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Eps.EpsTestFile;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks the stroke style and coordinate rules of the graphics state.</summary>
public sealed class EpsGraphicsTests
{
    /// <summary>The side of the canvas in pixels.</summary>
    private const int Side = 30;

    /// <summary>The row of the pixels along the middle of the capped line.</summary>
    private const int CapRow = 14;

    /// <summary>The row of the pixel in the corner of the square cap.</summary>
    private const int CornerRow = 19;

    /// <summary>The row of the pixels along the middle of the joined strokes.</summary>
    private const int JoinRow = 19;

    /// <summary>Draws the ends of a wide line with each cap style.</summary>
    /// <param name="style">The cap style number.</param>
    /// <param name="endPainted">Whether the pixel beside the end is painted.</param>
    /// <param name="cornerPainted">Whether the corner pixel of a square cap is painted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false, false)]
    [Arguments(1, true, false)]
    [Arguments(2, true, true)]
    public async Task Render_LineCap_ShapesTheEndOfTheLine(int style, bool endPainted, bool cornerPainted, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, $"10 setlinewidth {style} setlinecap 10 15 moveto 20 15 lineto stroke");

        var pixels = Render(source, Side, Side, cancellationToken);

        await Assert.That(At(pixels, Side, 0x06, CapRow) != 0).IsEqualTo(endPainted);
        await Assert.That(At(pixels, Side, 0x05, CornerRow) != 0).IsEqualTo(cornerPainted);
    }

    /// <summary>Draws a sharp corner with each join style and miter limit.</summary>
    /// <param name="style">The join style number.</param>
    /// <param name="limit">The miter limit.</param>
    /// <param name="roundPainted">Whether the pixel just past the corner is painted.</param>
    /// <param name="tipPainted">Whether the pixel at the miter tip is painted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 10, true, true)]
    [Arguments(0, 2, false, false)]
    [Arguments(1, 10, true, false)]
    [Arguments(2, 10, false, false)]
    public async Task Render_LineJoin_ShapesTheCorner(int style, int limit, bool roundPainted, bool tipPainted, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, $"4 setlinewidth {style} setlinejoin {limit} setmiterlimit 5 5 moveto 20 10 lineto 5 15 lineto stroke");

        var pixels = Render(source, Side, Side, cancellationToken);

        await Assert.That(At(pixels, Side, 0x15, JoinRow) != 0).IsEqualTo(roundPainted);
        await Assert.That(At(pixels, Side, 0x18, JoinRow) != 0).IsEqualTo(tipPainted);
    }

    /// <summary>Takes the absolute value of a negative line width.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_NegativeLineWidth_StrokesWithTheMagnitude(CancellationToken cancellationToken)
    {
        var negative = Render(Artwork(Side, Side, "-4 setlinewidth 5 15 moveto 25 15 lineto stroke"), Side, Side, cancellationToken);
        var positive = Render(Artwork(Side, Side, "4 setlinewidth 5 15 moveto 25 15 lineto stroke"), Side, Side, cancellationToken);

        await Assert.That(negative).IsEquivalentTo(positive);
    }

    /// <summary>Refuses style numbers and limits that PostScript does not define.</summary>
    /// <param name="command">The invalid style command.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("3 setlinecap")]
    [Arguments("-1 setlinecap")]
    [Arguments("3 setlinejoin")]
    [Arguments("0.5 setmiterlimit")]
    public async Task Render_InvalidStyle_ThrowsInvalidData(string command, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, command);

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts the smallest legal miter limit.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_MiterLimitOfOne_IsAccepted(CancellationToken cancellationToken) =>
        await Assert.That(Painted(Render(Artwork(Side, Side, "1 setmiterlimit"), Side, Side, cancellationToken))).IsEqualTo(0);

    /// <summary>Refuses to change the coordinate system while a path is open.</summary>
    /// <param name="command">The transform command.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("1 1 translate")]
    [Arguments("2 2 scale")]
    [Arguments("45 rotate")]
    public async Task Render_TransformDuringPath_ThrowsNotSupported(string command, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, $"0 0 moveto {command}");

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Restores the pen that was active at the matching save.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Restore_BringsBackThePen(CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, "gsave 1 0 0 setrgbcolor grestore 0 0 10 10 rectfill");

        await Assert.That(At(Render(source, Side, Side, cancellationToken), Side, 0x05, Side - 1)).IsEqualTo(Black);
    }
}
