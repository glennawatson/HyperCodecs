// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video;

namespace HyperCodecs.Tests;

/// <summary>Tests the bilinear resizing of a plane.</summary>
public sealed class PlaneResamplerTests
{
    /// <summary>The side of the source plane.</summary>
    private const int SourceSide = 8;

    /// <summary>The side of the target plane.</summary>
    private const int TargetSide = 4;

    /// <summary>The value of every sample of the flat plane.</summary>
    private const byte Flat = 77;

    /// <summary>Checks that a plane that is too short for its size is refused, whichever plane it is.</summary>
    /// <param name="sourceShort">Whether the source is the short plane.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Resample_ShortPlane_ThrowsArgument(bool sourceShort)
    {
        var resampler = new PlaneResampler(SourceSide, SourceSide, TargetSide, TargetSide);
        var source = new byte[(SourceSide * SourceSide) - (sourceShort ? 1 : 0)];
        var target = new byte[(TargetSide * TargetSide) - (sourceShort ? 0 : 1)];
        await Assert.That(() => resampler.Resample(source, target)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>Checks that a flat plane stays flat when it is made smaller.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Resample_FlatPlane_StaysFlat()
    {
        var resampler = new PlaneResampler(SourceSide, SourceSide, TargetSide, TargetSide);
        var source = new byte[SourceSide * SourceSide];
        source.AsSpan().Fill(Flat);
        var target = new byte[TargetSide * TargetSide];
        resampler.Resample(source, target);
        await Assert.That(Array.TrueForAll(target, static sample => sample == Flat)).IsTrue();
    }
}
