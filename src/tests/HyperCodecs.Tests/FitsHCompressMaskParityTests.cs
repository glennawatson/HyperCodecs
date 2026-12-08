// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar HCompress mask paths give identical output.</summary>
public sealed class FitsHCompressMaskParityTests
{
    /// <summary>The seed of the generated coefficients.</summary>
    private const int Seed = 11;

    /// <summary>Packs and applies rows of several widths with and without a lower row.</summary>
    /// <param name="width">The row width in coefficients.</param>
    /// <param name="withLower">Whether the row has a lower partner.</param>
    /// <param name="bit">The coefficient bit.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(2, true, 0)]
    [Arguments(7, true, 3)]
    [Arguments(8, false, 5)]
    [Arguments(33, true, 7)]
    [Arguments(34, false, 1)]
    [Arguments(64, true, 12)]
    [Arguments(65, false, 2)]
    public async Task Rows_VectorAndScalar_ProduceTheSameResult(int width, bool withLower, int bit)
    {
        var random = new SeededRandom(Seed + width);
        var upper = new long[width];
        var lower = withLower ? new long[width] : [];
        random.NextBytes(MemoryMarshal.AsBytes(upper.AsSpan()));
        random.NextBytes(MemoryMarshal.AsBytes(lower.AsSpan()));

        var groups = (width + 1) / sizeof(short);
        var vectorMasks = new byte[groups];
        var scalarMasks = new byte[groups];
        FitsHCompressMasks.PackRow(upper, lower, vectorMasks, bit, vectorize: true);
        FitsHCompressMasks.PackRow(upper, lower, scalarMasks, bit, vectorize: false);
        await Assert.That(vectorMasks.AsSpan().SequenceEqual(scalarMasks)).IsTrue();

        var vectorUpper = new long[width];
        var scalarUpper = new long[width];
        var vectorLower = withLower ? new long[width] : [];
        var scalarLower = withLower ? new long[width] : [];
        FitsHCompressMasks.ApplyRow(vectorMasks, vectorUpper, vectorLower, bit, vectorize: true);
        FitsHCompressMasks.ApplyRow(vectorMasks, scalarUpper, scalarLower, bit, vectorize: false);
        await Assert.That(vectorUpper.AsSpan().SequenceEqual(scalarUpper)).IsTrue();
        await Assert.That(vectorLower.AsSpan().SequenceEqual(scalarLower)).IsTrue();
    }
}
