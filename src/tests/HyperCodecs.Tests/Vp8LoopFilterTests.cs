// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks VP8 loop filter arithmetic and edge selection on synthetic sample planes.</summary>
public sealed class Vp8LoopFilterTests
{
    /// <summary>The number of samples on one side of a normal filter window.</summary>
    private const int Support = 4;

    /// <summary>The number of independent columns in a horizontal luma edge.</summary>
    private const int LumaEdge = Vp8Decode.MacroblockEdge;

    /// <summary>The number of sample rows used by the simple filter.</summary>
    private const int SimpleRows = 4;

    /// <summary>The number of random vectors to compare.</summary>
    private const int Samples = 192;

    /// <summary>The highest permitted edge difference threshold.</summary>
    private const int MaximumEdgeLimit = 193;

    /// <summary>The edge score of the sample boundary between luma 100 and 116.</summary>
    private const int StepScore = 40;

    /// <summary>Checks wide macroblock and narrow subblock corrections against hand-calculated samples.</summary>
    /// <param name="macroblock">Whether the edge lies between macroblocks.</param>
    /// <returns>A task that completes after validating the sample changes.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Normal_AppliesTheExpectedLowVarianceCorrection(bool macroblock)
    {
        byte[] pixels = [0x64, 0x64, 0x64, 0x64, 0x74, 0x74, 0x74, 0x74];
        byte[] expected = macroblock
            ? [0x64, 0x66, 0x68, 0x6B, 0x6D, 0x70, 0x72, 0x74]
            : [0x64, 0x64, 0x67, 0x6A, 0x6E, 0x71, 0x74, 0x74];
        Vp8LoopFilterKernel.Normal(pixels, new(Support, 1, 1, 1), new(StepScore, StepScore, 1, 0), macroblock);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that a high-variance boundary changes only the two nearest samples.</summary>
    /// <returns>A task that completes after validating the sample changes.</returns>
    [Test]
    public async Task Normal_ChangesOnlyTheClosestPairAtHighVariance()
    {
        const int InteriorLimit = 3;
        byte[] pixels = [0x64, 0x64, 0x61, 0x64, 0x74, 0x73, 0x73, 0x73];
        byte[] expected = [0x64, 0x64, 0x61, 0x68, 0x70, 0x73, 0x73, 0x73];
        Vp8LoopFilterKernel.Normal(pixels, new(Support, 1, 1, 1), new(StepScore + 1, StepScore, InteriorLimit, 1), macroblock: true);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies the simple filter's inclusive threshold and use of the outer taps.</summary>
    /// <returns>A task that completes after validating the sample changes.</returns>
    [Test]
    public async Task Simple_UsesTheInclusiveEdgeThreshold()
    {
        const int Center = 2;
        byte[] pixels = [0x64, 0x64, 0x74, 0x74];
        byte[] original = [0x64, 0x64, 0x74, 0x74];
        byte[] expected = [0x64, 0x68, 0x70, 0x74];
        var edge = new Vp8FilterEdge(Center, 1, 1, 1);
        Vp8LoopFilterKernel.Simple(pixels, edge, StepScore - 1);
        await Assert.That(pixels.AsSpan().SequenceEqual(original)).IsTrue();
        Vp8LoopFilterKernel.Simple(pixels, edge, StepScore);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the intra reference delta, the subblock mode delta and the sharpness cap.</summary>
    /// <returns>A task that completes after validating the four thresholds.</returns>
    [Test]
    public async Task Limits_AdjustOnlyIndependentlyPredictedSubblocksWithModeDelta()
    {
        const int Level = 20;
        const int Sharpness = 5;
        const int IntraDelta = -3;
        const int SubblockDelta = 6;
        const int MainOuterLimit = 42;
        const int MainInnerLimit = 38;
        const int SubblockOuterLimit = 54;
        const int SubblockInnerLimit = 50;
        const int InteriorLimit = 4;
        var settings = new Vp8LoopFilterSettings(Simple: false, Level, Sharpness, IntraDelta, SubblockDelta);
        var macroblock = Vp8LoopFilterLimits.Create(settings, subblockMode: false);
        var subblock = Vp8LoopFilterLimits.Create(settings, subblockMode: true);
        await Assert.That(macroblock).IsEqualTo(new(MainOuterLimit, MainInnerLimit, InteriorLimit, 1));
        await Assert.That(subblock).IsEqualTo(new(SubblockOuterLimit, SubblockInnerLimit, InteriorLimit, 1));
        await Assert.That(Vp8LoopFilterLimits.Create(settings with { Level = 0 }, subblockMode: true).MacroEdge).IsEqualTo(0);
    }

    /// <summary>Verifies that filtering is skipped inside zero-residue full-block luma predictions.</summary>
    /// <param name="cancellationToken">Cancels filtering.</param>
    /// <returns>A task that completes after checking whether each plane changed.</returns>
    [Test]
    public async Task Simple_SkipsChromaAndHonorsTheInternalEdgeFlag(CancellationToken cancellationToken)
    {
        const int PlaneSamples = LumaEdge * LumaEdge;
        const int Level = 20;
        var pixels = new byte[PlaneSamples + (PlaneSamples >> 1)];
        for (var row = 0; row < LumaEdge; row++)
        {
            const int Half = LumaEdge >> 1;
            pixels.AsSpan(row * LumaEdge, Half).Fill(0x64);
            pixels.AsSpan((row * LumaEdge) + Half, Half).Fill(0x74);
        }

        // Give each chroma plane its own step so an incorrect chroma filter would be visible.
        const int ChromaEdge = LumaEdge >> 1;
        const int ChromaHalf = ChromaEdge >> 1;
        for (var offset = PlaneSamples; offset < pixels.Length; offset += ChromaEdge)
        {
            pixels.AsSpan(offset, ChromaHalf).Fill(0x64);
            pixels.AsSpan(offset + ChromaHalf, ChromaHalf).Fill(0x74);
        }

        var expected = pixels.AsSpan().ToArray();
        var settings = new Vp8LoopFilterSettings(Simple: true, Level, Sharpness: 0, IntraDelta: 0, SubblockDelta: 0);
        Vp8LoopFilter.Apply(new(pixels, LumaEdge, LumaEdge), [new(SubblockMode: false, FilterInner: false)], settings, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
        Vp8LoopFilter.Apply(new(pixels, LumaEdge, LumaEdge), [new(SubblockMode: true, FilterInner: true)], settings, cancellationToken);
        await Assert.That(pixels.AsSpan(0, PlaneSamples).SequenceEqual(expected.AsSpan(0, PlaneSamples))).IsFalse();
        await Assert.That(pixels.AsSpan(PlaneSamples).SequenceEqual(expected.AsSpan(PlaneSamples))).IsTrue();
    }

    /// <summary>Compares every SIMD lane with the scalar simple filter on generated input samples and limits.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void Simple_HorizontalVectorMatchesScalar(CancellationToken cancellationToken)
    {
        const int Length = SimpleRows * LumaEdge;
        Gen.Int[0, MaximumEdgeLimit].SelectMany(static limit =>
            Gen.Byte.Array[Length].Select(pixels => new SimpleCase(limit, pixels)))
            .Sample(
                test =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    const int FirstAfter = Length >> 1;
                    var edge = new Vp8FilterEdge(FirstAfter, LumaEdge, 1, LumaEdge);
                    var scalar = test.Pixels.AsSpan().ToArray();
                    var vector = test.Pixels.AsSpan().ToArray();
                    Vp8LoopFilterKernel.Simple(scalar, edge, test.Limit);
                    Vp8SimpleFilterVector.Apply(vector, edge, test.Limit);
                    return scalar.AsSpan().SequenceEqual(vector);
                },
                iter: Samples,
                threads: 1);
    }

    /// <summary>A generated value for the simple filter's threshold and sample plane.</summary>
    /// <param name="Limit">The edge difference threshold.</param>
    /// <param name="Pixels">The four rows surrounding the edge.</param>
    private sealed record SimpleCase(int Limit, byte[] Pixels);
}
