// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests the conversion of MPEG-1 predictors to the half-sample lattice.</summary>
public sealed class MpegVideoPredictionTests
{
    /// <summary>The horizontal predictor.</summary>
    private const int Horizontal = 5;

    /// <summary>The vertical predictor.</summary>
    private const int Vertical = -3;

    /// <summary>The forward and backward code with no precision flag.</summary>
    private const int CodeBits = 1;

    /// <summary>Checks that full-sample predictors are doubled to half samples.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToHalfPixel_FullSamplePredictor_DoublesBothComponents() =>
        await Assert.That(MpegVideoPrediction.ToHalfPixel(new(Horizontal, Vertical), new(CodeBits, CodeBits, true))).IsEqualTo(new(Horizontal << 1, Vertical << 1));

    /// <summary>Checks that half-sample predictors are kept as they are.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToHalfPixel_HalfSamplePredictor_KeepsBothComponents() =>
        await Assert.That(MpegVideoPrediction.ToHalfPixel(new(Horizontal, Vertical), new(CodeBits, CodeBits, false))).IsEqualTo(new(Horizontal, Vertical));
}
