// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Checks the VP9 compressed header probability updates with partitions made by an encoder.</summary>
public sealed class Vp9ProbabilityHeaderTests
{
    /// <summary>The probability the stream uses for the "unchanged" flags.</summary>
    private const int UnchangedProbability = 252;

    /// <summary>The number of plane groups the compressed header updates.</summary>
    private const int PlaneGroups = 2;

    /// <summary>The width of the first delta literal.</summary>
    private const int DeltaWidth = 4;

    /// <summary>The default skip probabilities.</summary>
    private static readonly byte[] DefaultSkips = [0xC0, 0x80, 0x40];

    /// <summary>Checks that a header that changes nothing leaves the default skip probabilities in place.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoUpdates_KeepsDefaults()
    {
        var writer = new Vp9TestBoolWriter();
        writer.WriteBit(false);
        WriteUnchanged(writer, Vp9ProbabilityHeader.Skips);
        var coefficients = new byte[Vp9ProbabilityHeader.Coefficients];
        var skips = new byte[Vp9ProbabilityHeader.Skips];
        Vp9ProbabilityHeader.Read(writer.Finish(), coefficients, skips);
        await Assert.That(skips.AsSpan().SequenceEqual(DefaultSkips)).IsTrue();
        await Assert.That(coefficients.AsSpan().SequenceEqual(Vp9CoefficientTables.Default[..Vp9ProbabilityHeader.Coefficients])).IsTrue();
    }

    /// <summary>Checks that a coefficient update and a consumed inter-model update leave the rest of the model alone.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CoefficientAndInterUpdates_AreConsumed()
    {
        var writer = new Vp9TestBoolWriter();
        writer.WriteBit(true);
        for (var plane = 0; plane < PlaneGroups; plane++)
        {
            writer.Write(true, UnchangedProbability);
            writer.WriteBit(false);
            writer.WriteLiteral(0, DeltaWidth);
            WriteUnchanged(writer, Vp9ProbabilityHeader.CoefficientsPerPlane - 1);
            writer.Write(true, UnchangedProbability);
            writer.WriteBit(false);
            writer.WriteLiteral(0, DeltaWidth);
            WriteUnchanged(writer, Vp9ProbabilityHeader.CoefficientsPerPlane - 1);
        }

        WriteUnchanged(writer, Vp9ProbabilityHeader.Skips);
        var coefficients = new byte[Vp9ProbabilityHeader.Coefficients];
        var skips = new byte[Vp9ProbabilityHeader.Skips];
        Vp9ProbabilityHeader.Read(writer.Finish(), coefficients, skips);
        await Assert.That(coefficients[0]).IsNotEqualTo(Vp9CoefficientTables.Default[0]);
        await Assert.That(coefficients[1]).IsEqualTo(Vp9CoefficientTables.Default[1]);
        await Assert.That(skips[0]).IsEqualTo((byte)0xC0);
    }

    /// <summary>Writes flags that say the next probabilities are unchanged.</summary>
    /// <param name="writer">The partition writer.</param>
    /// <param name="count">The number of flags.</param>
    private static void WriteUnchanged(Vp9TestBoolWriter writer, int count)
    {
        for (var index = 0; index < count; index++)
        {
            writer.Write(false, UnchangedProbability);
        }
    }
}
