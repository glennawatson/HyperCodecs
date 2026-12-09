// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector deblocking filters refuse an edge that reaches outside its plane.</summary>
public sealed class H264DeblockEdgeGuardTests
{
    /// <summary>The width of the test plane.</summary>
    private const int Stride = 32;

    /// <summary>The height of the test plane.</summary>
    private const int Rows = 32;

    /// <summary>A threshold that lets the filter go on.</summary>
    private const int Threshold = 10;

    /// <summary>The boundary strength of the edges.</summary>
    private const int Strength = 2;

    /// <summary>The position inside the plane the edge starts at, far from every side.</summary>
    private const int Inside = (Stride * Rows / 2) + (Stride / 2);

    /// <summary>The position that leaves no room for the samples before the edge.</summary>
    private const int TooEarly = 1;

    /// <summary>Checks that an edge that starts too close to the start of the plane is refused.</summary>
    /// <param name="vertical">Whether the edge is vertical.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Filter_EdgeBeforeTheStartOfThePlane_IsRefused(bool vertical) =>
        await Assert.That(() => Filter(vertical, TooEarly)).Throws<InvalidDataException>();

    /// <summary>Checks that an edge that ends past the end of the plane is refused.</summary>
    /// <param name="vertical">Whether the edge is vertical.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Filter_EdgePastTheEndOfThePlane_IsRefused(bool vertical) =>
        await Assert.That(() => Filter(vertical, (Stride * Rows) - 1)).Throws<InvalidDataException>();

    /// <summary>Checks that an edge well inside the plane is filtered without error.</summary>
    /// <param name="vertical">Whether the edge is vertical.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Filter_EdgeInsideThePlane_IsAccepted(bool vertical) =>
        await Assert.That(() => Filter(vertical, Inside)).ThrowsNothing();

    /// <summary>Filters one edge of a plane of equal samples.</summary>
    /// <param name="vertical">Whether the edge is vertical.</param>
    /// <param name="start">The index of the first sample after the edge.</param>
    private static void Filter(bool vertical, int start)
    {
        var plane = new byte[Stride * Rows];
        var limits = new H264EdgeLimits(Threshold, Threshold, Threshold);
        int[] strengths = [Strength, Strength, Strength, Strength];
        if (vertical)
        {
            H264DeblockVertical.Filter(plane, start, Stride, strengths, limits, false);
            return;
        }

        H264DeblockHorizontal.Filter(plane, start, Stride, strengths, limits, false);
    }
}
