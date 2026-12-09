// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Checks the range check and the predictors of JPEG XR average coefficients.</summary>
public sealed class JpegXrCoefficientsTests
{
    /// <summary>Accepts the ends of the signed 32-bit range.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CheckRange_EndsOfTheRange_ReturnsTheValue()
    {
        await Assert.That(JpegXrCoefficients.CheckRange(int.MinValue)).IsEqualTo(int.MinValue);
        await Assert.That(JpegXrCoefficients.CheckRange(int.MaxValue)).IsEqualTo(int.MaxValue);
    }

    /// <summary>Rejects values just beyond either end of the signed 32-bit range.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CheckRange_BeyondTheRange_ThrowsInvalidData()
    {
        await Assert.That(static () => JpegXrCoefficients.CheckRange((long)int.MaxValue + 1)).Throws<InvalidDataException>();
        await Assert.That(static () => JpegXrCoefficients.CheckRange((long)int.MinValue - 1)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a sum that leaves the signed 32-bit range.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Add_SumBeyondTheRange_ThrowsInvalidData()
    {
        var residual = new JpegXrCoefficients(int.MaxValue, 0, 0);
        var predictor = new JpegXrCoefficients(1, 0, 0);
        await Assert.That(() => JpegXrCoefficients.Add(residual, predictor)).Throws<InvalidDataException>();
    }
}
