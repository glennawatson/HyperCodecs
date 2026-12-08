// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks how motion vectors are scaled by the distances between pictures (8.5.3.2.7).</summary>
public sealed class H265MotionScalingTests
{
    /// <summary>The x of the vector the tests scale.</summary>
    private const int X = 12;

    /// <summary>The y of the vector the tests scale.</summary>
    private const int Y = -8;

    /// <summary>The distance the vector spans.</summary>
    private const int Span = 2;

    /// <summary>Checks that a vector that spans no distance is returned as it is.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Scale_ZeroDistance_ReturnsTheVector()
    {
        var vector = new MotionVector(X, Y);
        await Assert.That(H265MotionScaling.Scale(vector, 0, Span)).IsEqualTo(vector);
    }

    /// <summary>Checks that doubling the distance doubles the vector and that a distance in the other direction reverses it.</summary>
    /// <param name="wanted">The distance wanted.</param>
    /// <param name="factor">The expected factor.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Span, 1)]
    [Arguments(Span * 2, 2)]
    [Arguments(-Span, -1)]
    public async Task Scale_WantedDistance_ScalesTheVector(int wanted, int factor) =>
        await Assert.That(H265MotionScaling.Scale(new(X, Y), Span, wanted)).IsEqualTo(new(X * factor, Y * factor));
}
