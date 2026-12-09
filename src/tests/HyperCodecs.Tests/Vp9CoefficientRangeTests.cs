// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Checks that a VP9 coefficient beyond the range of 16 bit reconstruction is refused.</summary>
public sealed class Vp9CoefficientRangeTests
{
    /// <summary>The token of the largest coefficient category.</summary>
    private const int LargestCategoryToken = 10;

    /// <summary>The token of a coefficient of one.</summary>
    private const int OneToken = 1;

    /// <summary>The first byte, which keeps the zero marker clear.</summary>
    private const byte MarkerSafe = 0x7F;

    /// <summary>The number of bytes of ones after the first byte.</summary>
    private const int Ones = 16;

    /// <summary>Checks that the largest category with every extra bit set is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadValue_BeyondTheReconstructionRange_IsRefused() =>
        await Assert.That(static () => Read(LargestCategoryToken)).Throws<InvalidDataException>();

    /// <summary>Checks that a small coefficient is accepted.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadValue_OfASmallToken_IsAccepted() =>
        await Assert.That(Math.Abs(Read(OneToken))).IsGreaterThan(0);

    /// <summary>Reads one coefficient value from a partition of ones.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The value.</returns>
    private static int Read(int token)
    {
        var data = new byte[Ones + 1];
        Array.Fill(data, byte.MaxValue);
        data[0] = MarkerSafe;
        var reader = new Vp9BoolReader(data);
        return Vp9Tokens.ReadValue(ref reader, token);
    }
}
