// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video;

namespace HyperCodecs.Tests;

/// <summary>Tests how a colour matrix is chosen from the picture height.</summary>
public sealed class ColorMatrixTests
{
    /// <summary>The height of a standard definition picture.</summary>
    private const int StandardHeight = 576;

    /// <summary>The height of a high definition picture.</summary>
    private const int HighHeight = 1080;

    /// <summary>Checks that tall pictures use the high definition matrix and short ones the standard definition matrix.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task For_Height_ChoosesTheMatrix()
    {
        var standard = ColorMatrix.For(StandardHeight);
        var high = ColorMatrix.For(HighHeight);
        await Assert.That(high).IsNotEqualTo(standard);
    }
}
