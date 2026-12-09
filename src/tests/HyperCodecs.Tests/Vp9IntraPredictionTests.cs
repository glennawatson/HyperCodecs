// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Checks the VP9 intra predictor for modes that no stream can carry.</summary>
public sealed class Vp9IntraPredictionTests
{
    /// <summary>The number of samples per plane row.</summary>
    private const int Stride = 8;

    /// <summary>The first mode index after the ten VP9 intra modes.</summary>
    private const int FirstInvalidMode = 10;

    /// <summary>Checks that a mode outside the ten VP9 intra modes is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_ModeOutsideTheTen_ThrowsInvalidData()
    {
        var plane = new byte[Stride * Stride];
        await Assert.That(() => Vp9IntraPrediction.Predict(plane, Stride, 0, 0, new(false, false, false), FirstInvalidMode)).Throws<InvalidDataException>();
    }
}
