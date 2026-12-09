// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Eps.EpsTestFile;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks the range and width limits of path painting.</summary>
public sealed class EpsPathDrawingTests
{
    /// <summary>The side of the canvas in pixels.</summary>
    private const int Side = 10;

    /// <summary>Paints nothing when there is no path to paint.</summary>
    /// <param name="command">The paint command.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("fill")]
    [Arguments("eofill")]
    [Arguments("stroke")]
    public async Task Render_PaintWithoutPath_PaintsNothing(string command, CancellationToken cancellationToken) =>
        await Assert.That(Painted(Render(Artwork(Side, Side, command), Side, Side, cancellationToken))).IsEqualTo(0);

    /// <summary>Strokes a rectangle that has no width.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_StrokedRectangleWithoutWidth_StillStrokes(CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, "2 setlinewidth 2 2 0 6 rectstroke");

        await Assert.That(Painted(Render(source, Side, Side, cancellationToken))).IsGreaterThan(0);
    }

    /// <summary>Refuses a stroke whose width is zero or too large to draw.</summary>
    /// <param name="width">The line width.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("20000000")]
    public async Task Render_StrokeWidthOutOfRange_ThrowsNotSupported(string width, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, $"{width} setlinewidth 0 0 moveto 5 5 lineto stroke");

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses points that are too far from the origin before or after the transform.</summary>
    /// <param name="command">The command that places a far point.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("20000000 0 moveto")]
    [Arguments("0 20000000 moveto")]
    [Arguments("1000000 1000000 scale 100 100 moveto")]
    [Arguments("0 0 moveto 0 0 20000000 0 0 0 curveto")]
    [Arguments("0 0 moveto 0 0 0 20000000 0 0 curveto")]
    [Arguments("0 0 moveto 0 0 0 0 20000000 0 curveto")]
    [Arguments("0 0 20000000 0 rectfill")]
    [Arguments("20000000 0 1 1 rectfill")]
    public async Task Render_PointOutOfRange_ThrowsNotSupported(string command, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, command);

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<NotSupportedException>();
    }
}
