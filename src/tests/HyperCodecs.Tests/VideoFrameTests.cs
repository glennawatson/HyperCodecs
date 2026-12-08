// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests the optional alpha plane of a picture.</summary>
public sealed class VideoFrameTests
{
    /// <summary>The side of the test picture.</summary>
    private const int Side = 4;

    /// <summary>Checks that the alpha plane comes and goes, and is kept when asked for twice.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetAlpha_OnOffAndRepeated_ResizesThePlane()
    {
        var frame = new VideoFrame(Side, Side, 0);
        frame.SetAlpha(true);
        var plane = frame.Alpha;
        frame.SetAlpha(true);
        await Assert.That(frame.Alpha.Length).IsEqualTo(Side * Side);
        await Assert.That(frame.Alpha).IsSameReferenceAs(plane);
        frame.SetAlpha(false);
        await Assert.That(frame.Alpha.Length).IsEqualTo(0);
        frame.SetAlpha(false);
        await Assert.That(frame.Alpha.Length).IsEqualTo(0);
    }
}
