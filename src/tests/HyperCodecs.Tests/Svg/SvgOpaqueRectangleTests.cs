// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Images;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the whole-row rectangle fill.</summary>
public sealed class SvgOpaqueRectangleTests
{
    /// <summary>The side of the surface.</summary>
    private const int Side = 8;

    /// <summary>Fills only when the bounds are wide enough, nonempty and fully covered.</summary>
    /// <param name="left">The left bound.</param>
    /// <param name="top">The top bound.</param>
    /// <param name="right">The right bound.</param>
    /// <param name="bottom">The bottom bound.</param>
    /// <param name="rectangleSize">The rectangle width and height.</param>
    /// <param name="expected">Whether the rows were written.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0, 8, 8, 8F, true)]
    [Arguments(0, 0, 3, 8, 8F, false)]
    [Arguments(0, 4, 8, 4, 8F, false)]
    [Arguments(0, 0, 8, 8, 4F, false)]
    [Arguments(0, 0, 8, 8, 7.5F, false)]
    public async Task TryFill_Bounds_FillsOnlyWhenCovered(int left, int top, int right, int bottom, float rectangleSize, bool expected, CancellationToken cancellationToken) =>
        await Assert.That(Fill(new(left, top, right, bottom), rectangleSize, cancellationToken)).IsEqualTo(expected);

    /// <summary>Runs one fill on a fresh surface.</summary>
    /// <param name="bounds">The device bounds.</param>
    /// <param name="rectangleSize">The rectangle width and height.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    /// <returns>Whether the rows were written.</returns>
    private static bool Fill(SvgRasterSvgBounds bounds, float rectangleSize, CancellationToken cancellationToken)
    {
        var pixels = new byte[Side * Side * ImageSize.PixelBytes];
        var surface = new SvgSurface(new(Side, Side), pixels, cancellationToken);
        return SvgOpaqueRectangle.TryFill(surface, bounds, new(0, 0, rectangleSize, rectangleSize), new(1, 0x02, 0x03, byte.MaxValue), Matrix3x2.Identity);
    }
}
