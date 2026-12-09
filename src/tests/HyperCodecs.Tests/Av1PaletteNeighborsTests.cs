// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Checks ordering and probability contexts for AV1 palette neighbors.</summary>
public sealed class Av1PaletteNeighborsTests
{
    /// <summary>Checks the rank of each index, including tie ordering and unobserved indices.</summary>
    /// <param name="left">The left palette index.</param>
    /// <param name="above">The upper palette index.</param>
    /// <param name="diagonal">The upper-left palette index.</param>
    /// <param name="context">The expected probability row.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(7, 0, 5, 1)]
    [Arguments(2, 7, 2, 2)]
    [Arguments(0, 4, 4, 2)]
    [Arguments(5, 5, 1, 3)]
    [Arguments(7, 7, 7, 4)]
    public async Task GetOrder_InteriorSamples_MatchesReferenceScores(byte left, byte above, byte diagonal, int context)
    {
        const int Width = 2;
        var order = Av1PaletteNeighbors.GetOrder([diagonal, above, left, 0], Width, 1, 1);
        var expected = ReferenceOrder(left, above, diagonal);
        await Assert.That(order.Context).IsEqualTo(context);
        for (var rank = 0; rank < expected.Length; rank++)
        {
            await Assert.That(order.Decode(rank)).IsEqualTo(expected[rank]);
            await Assert.That(order.Encode(expected[rank])).IsEqualTo(rank);
        }
    }

    /// <summary>Implements the specification's score sort as an independent test oracle.</summary>
    /// <param name="left">The left palette index.</param>
    /// <param name="above">The upper palette index.</param>
    /// <param name="diagonal">The upper-left palette index.</param>
    /// <returns>The expected indices in coded order.</returns>
    private static byte[] ReferenceOrder(byte left, byte above, byte diagonal)
    {
        const int CardinalWeight = 2;
        var scores = new int[Av1Palette.MaximumColors];
        scores[left] += CardinalWeight;
        scores[above] += CardinalWeight;
        scores[diagonal]++;
        return Enumerable.Range(0, scores.Length).OrderByDescending(index => scores[index]).Select(static index => (byte)index).ToArray();
    }
}
