// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks path state bookkeeping.</summary>
public sealed class SvgPathStateTests
{
    /// <summary>Starts a new subpath at the current point after a close, then copies independently.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_AfterClose_IsIndependent()
    {
        var state = new SvgPathState();
        state.Move(new(1, 1));
        state.Line(new(0x02, 0x02));
        state.Close();
        state.StartSegment().Add(new(0x03, 0x03));
        state.Previous = 'Q';
        state.SetCurveEnd(new(0x04, 0x04), new(0x03, 0x03));

        var copy = state.Copy();
        copy.Line(new(0x09, 0x09));
        copy.Finish(false);

        await Assert.That(copy.Contours.Count).IsEqualTo(0x02);
        await Assert.That(state.Contours.Count).IsEqualTo(1);
        await Assert.That(copy.Current).IsEqualTo(new(0x09, 0x09));
        await Assert.That(copy.Previous).IsEqualTo('Q');
    }

    /// <summary>Reflects a control point only after a matching command.</summary>
    /// <param name="previous">The previous command.</param>
    /// <param name="expectedX">The expected x of the reflected point.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments('C', 6F)]
    [Arguments('S', 6F)]
    [Arguments('L', 4F)]
    public async Task Reflect_Previous_ReflectsOnlyAfterACurve(char previous, float expectedX)
    {
        var state = new SvgPathState();
        state.Move(new(0, 0));
        state.SetCurveEnd(new(0x04, 0x04), new(0x02, 0x02));
        state.Previous = previous;

        await Assert.That(state.Reflect('C', 'S').X).IsEqualTo(expectedX);
    }

    /// <summary>Ignores finishing an empty path.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Finish_Empty_AddsNoContour()
    {
        var state = new SvgPathState();

        state.Finish(true);

        await Assert.That(state.Contours.Count).IsEqualTo(0);
    }
}
