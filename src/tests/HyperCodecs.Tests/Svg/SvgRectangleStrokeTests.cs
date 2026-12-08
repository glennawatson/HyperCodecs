// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the interior box that skips stroke tests.</summary>
public sealed class SvgRectangleStrokeTests
{
    /// <summary>Returns no box when the rectangle is thin, huge, or the stroke is too wide or too fine.</summary>
    /// <param name="width">The rectangle width.</param>
    /// <param name="height">The rectangle height.</param>
    /// <param name="radius">The half stroke width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0.5F, 10F, 1F)]
    [Arguments(10F, 0.5F, 1F)]
    [Arguments(float.MaxValue, float.MaxValue, 1F)]
    [Arguments(10F, 10F, 0F)]
    [Arguments(10F, 10F, 6F)]
    [Arguments(10F, 10F, 5F)]
    public async Task Interior_Unusable_ReturnsNull(float width, float height, float radius) =>
        await Assert.That(SvgRectangleStroke.Interior(new(0, 0, width, height), radius) is null).IsTrue();

    /// <summary>Returns the inset box when the stroke leaves room.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Interior_Roomy_ReturnsAnInsetBox() =>
        await Assert.That(SvgRectangleStroke.Interior(new(0, 0, 0x0A, 0x0A), 1) is not null).IsTrue();
}
