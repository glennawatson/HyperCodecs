// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks which samples of a rounded rectangle need contour tests.</summary>
public sealed class SvgRoundedFillTests
{
    /// <summary>A twenty-by-twenty box with corners of radius six.</summary>
    private static readonly SvgRoundedFill Fill = new(new(0, 0, 20, 20), new(6, 6));

    /// <summary>Reports every visible sample as covered or in need of a test, by pixel position.</summary>
    /// <param name="x">The pixel column.</param>
    /// <param name="y">The pixel row.</param>
    /// <param name="resolved">Whether no sample needs a contour test.</param>
    /// <param name="covered">Whether all four lanes are covered.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(100, 100, true, false)]
    [Arguments(10, 10, true, true)]
    [Arguments(0, 0, false, false)]
    public async Task TryCover_Pixel_ClassifiesTheLanes(int x, int y, bool resolved, bool covered)
    {
        var done = Fill.TryCover(SvgSamples.Pixel(x, y), SvgSamples.AllLanes, out var lanes);

        await Assert.That(done).IsEqualTo(resolved);
        await Assert.That(lanes == SvgSamples.AllLanes).IsEqualTo(covered);
    }
}
