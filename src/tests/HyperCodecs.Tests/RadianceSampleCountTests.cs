// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the size validation of the Radiance sample buffer.</summary>
public sealed class RadianceSampleCountTests
{
    /// <summary>Rejects dimensions that are empty or do not fit one span.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(1, 0)]
    [Arguments(int.MaxValue, 1)]
    [Arguments(1, int.MaxValue)]
    public async Task GetSampleCount_InvalidSize_Throws(int width, int height) =>
        await Assert.That(() => RadianceImages.GetSampleCount(new(width, height))).Throws<InvalidDataException>();
}
