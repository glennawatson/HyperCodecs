// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks that sample adaptive offset gives the same samples whichever vectors are used, and when each kind of vector is chosen.</summary>
public sealed class H265SampleAdaptiveOffsetVectorTests
{
    /// <summary>The width of the test plane.</summary>
    private const int PlaneWidth = 48;

    /// <summary>The height of the test plane.</summary>
    private const int PlaneHeight = 16;

    /// <summary>The bit depth of the samples.</summary>
    private const int BitDepth = 8;

    /// <summary>The largest sample value.</summary>
    private const int Maximum = 255;

    /// <summary>The first column of the block.</summary>
    private const int BlockX = 8;

    /// <summary>The first row of the block.</summary>
    private const int BlockY = 4;

    /// <summary>The width of the block.</summary>
    private const int BlockWidth = 32;

    /// <summary>The height of the block.</summary>
    private const int BlockHeight = 8;

    /// <summary>The prime that spreads the sample values.</summary>
    private const int Spread = 31;

    /// <summary>The number of different sample values.</summary>
    private const int Values = 251;

    /// <summary>The number of 3x3 coding tree blocks around a block.</summary>
    private const int Neighbourhood = 9;

    /// <summary>The first of the four bands that get an offset.</summary>
    private const int LeftBand = 6;

    /// <summary>The number of edge classes.</summary>
    private const int EdgeClasses = 4;

    /// <summary>The horizontal distances to the first and second neighbour of each edge class.</summary>
    private static readonly int[][] Directions = [[-1, 0, 1, 0], [0, -1, 0, 1], [-1, -1, 1, 1], [1, -1, -1, 1]];

    /// <summary>The four offsets.</summary>
    private static readonly int[] Offsets = [4, 2, -2, -4];

    /// <summary>Checks which combinations of conditions choose 128 bit vectors.</summary>
    /// <param name="accelerated">Whether the processor accelerates 128 bit vectors.</param>
    /// <param name="protectedSamples">Whether some samples may be exempt.</param>
    /// <param name="bitDepth">The bit depth of the component.</param>
    /// <param name="fits">Whether the block is wide enough for a vector.</param>
    /// <param name="expected">Whether vectors are used.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false, 8, true, true)]
    [Arguments(false, false, 8, true, false)]
    [Arguments(true, true, 8, true, false)]
    [Arguments(true, false, 16, true, false)]
    [Arguments(true, false, 8, false, false)]
    public async Task UseVectors_NeedsEveryCondition(bool accelerated, bool protectedSamples, int bitDepth, bool fits, bool expected) =>
        await Assert.That(H265SampleAdaptiveOffset.UseVectors(accelerated, protectedSamples, bitDepth, fits)).IsEqualTo(expected);

    /// <summary>Checks which combinations choose vectors wider than 128 bits.</summary>
    /// <param name="accelerated">Whether the processor accelerates vectors.</param>
    /// <param name="lanes">The 16 bit values in the widest vector.</param>
    /// <param name="expected">Whether the wide routines are used.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, 16, true)]
    [Arguments(true, 8, false)]
    [Arguments(false, 16, false)]
    public async Task UseWideRun_NeedsAcceleratedVectorsWiderThan128Bits(bool accelerated, int lanes, bool expected) =>
        await Assert.That(H265SampleAdaptiveOffset.UseWideRun(accelerated, lanes)).IsEqualTo(expected);

    /// <summary>Checks that every edge class gives the same samples with no vectors, with 128 bit vectors and with wide vectors.</summary>
    /// <param name="edgeClass">The edge class.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task EdgeLine_GivesTheSameSamplesWithEveryChoiceOfVectors(int edgeClass)
    {
        var scalar = Edge(edgeClass, new(Maximum, false, false, false));
        var narrow = Edge(edgeClass, new(Maximum, false, true, false));
        var wide = Edge(edgeClass, new(Maximum, false, true, true));
        await Assert.That(narrow.AsSpan().SequenceEqual(scalar)).IsTrue();
        await Assert.That(wide.AsSpan().SequenceEqual(scalar)).IsTrue();
        await Assert.That(scalar.AsSpan().SequenceEqual(Plane())).IsFalse();
    }

    /// <summary>Checks that band offset gives the same samples with and without vectors.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyBand_GivesTheSameSamplesWithAndWithoutVectors()
    {
        var scalar = Band(new(Maximum, false, false, false));
        var vectors = Band(new(Maximum, false, true, false));
        await Assert.That(vectors.AsSpan().SequenceEqual(scalar)).IsTrue();
        await Assert.That(scalar.AsSpan().SequenceEqual(Plane())).IsFalse();
    }

    /// <summary>Makes a plane of spread sample values.</summary>
    /// <returns>The plane.</returns>
    private static ushort[] Plane()
    {
        var plane = new ushort[PlaneWidth * PlaneHeight];
        for (var index = 0; index < plane.Length; index++)
        {
            plane[index] = (ushort)((index * Spread) % Values);
        }

        return plane;
    }

    /// <summary>Makes a block over a plane.</summary>
    /// <param name="source">The samples before filtering.</param>
    /// <param name="target">Receives the filtered samples.</param>
    /// <returns>The block.</returns>
    private static H265SampleAdaptiveOffsetBlock Block(ushort[] source, ushort[] target) =>
        new(0, 0, source, target, new BlockRect(BlockX, BlockY, BlockWidth, BlockHeight), PlaneWidth, PlaneHeight, BitDepth);

    /// <summary>Applies edge offset of a class to the block, row by row.</summary>
    /// <param name="edgeClass">The edge class.</param>
    /// <param name="limits">The largest sample value and which paths apply.</param>
    /// <returns>The filtered plane.</returns>
    private static ushort[] Edge(int edgeClass, H265SampleAdaptiveOffsetLimits limits)
    {
        var source = Plane();
        var target = Plane();
        var block = Block(source, target);
        var context = new H265SliceContext(new H265PredictionBuffers());
        var allowed = new bool[Neighbourhood];
        Array.Fill(allowed, true);
        var direction = Directions[edgeClass % EdgeClasses];
        var neighbours = new H265SampleAdaptiveOffsetNeighbours(direction[0], direction[1], direction[2], direction[3]);
        for (var y = BlockY; y < BlockY + BlockHeight; y++)
        {
            H265SampleAdaptiveOffset.EdgeLine(context, block, allowed, y, neighbours, Offsets, limits);
        }

        return target;
    }

    /// <summary>Applies band offset to the block.</summary>
    /// <param name="limits">The largest sample value and which paths apply.</param>
    /// <returns>The filtered plane.</returns>
    private static ushort[] Band(H265SampleAdaptiveOffsetLimits limits)
    {
        var source = Plane();
        var target = Plane();
        var context = new H265SliceContext(new H265PredictionBuffers());
        H265SampleAdaptiveOffset.ApplyBand(context, Block(source, target), LeftBand, Offsets, limits);
        return target;
    }
}
