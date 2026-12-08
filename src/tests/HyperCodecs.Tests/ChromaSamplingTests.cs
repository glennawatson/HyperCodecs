// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests the subsampling that each chroma format idc has.</summary>
public sealed class ChromaSamplingTests
{
    /// <summary>Checks the horizontal and vertical subsampling of every format.</summary>
    /// <param name="format">The chroma format idc.</param>
    /// <param name="width">The expected horizontal subsampling.</param>
    /// <param name="height">The expected vertical subsampling.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ChromaSampling.Monochrome, 1, 1)]
    [Arguments(ChromaSampling.Yuv420, 2, 2)]
    [Arguments(ChromaSampling.Yuv422, 2, 1)]
    [Arguments(ChromaSampling.Yuv444, 1, 1)]
    public async Task SubWidthAndSubHeight_EveryFormat_GiveTheSubsampling(int format, int width, int height)
    {
        await Assert.That(ChromaSampling.SubWidth(format)).IsEqualTo(width);
        await Assert.That(ChromaSampling.SubHeight(format)).IsEqualTo(height);
    }
}
