// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks that an edge is filtered the same way whether the hardware accelerates vectors or not, and whether its segments have equal strengths or not.</summary>
public sealed class H264DeblockEdgeChoiceTests
{
    /// <summary>The samples in a row of the test plane.</summary>
    private const int Stride = 64;

    /// <summary>The rows of the test plane.</summary>
    private const int Rows = 32;

    /// <summary>The index of the first sample after the edge, well inside the plane.</summary>
    private const int Start = (Stride * 8) + 8;

    /// <summary>The samples in a segment of a luma edge.</summary>
    private const int SegmentLength = 4;

    /// <summary>The alpha and beta thresholds.</summary>
    private const int Threshold = 40;

    /// <summary>The index used to pick the clipping limit.</summary>
    private const int IndexA = 30;

    /// <summary>The base value of the samples.</summary>
    private const int Level = 100;

    /// <summary>The prime that spreads the sample values.</summary>
    private const int Spread = 7;

    /// <summary>The number of different noise values.</summary>
    private const int NoiseValues = 13;

    /// <summary>The strengths of the four segments: all weak, all strong, and a mix that vectors cannot filter whole.</summary>
    private static readonly int[][] StrengthSets = [[1, 2, 1, 2], [4, 4, 4, 4], [4, 0, 4, 4]];

    /// <summary>Checks that every mix of edge direction, vector hardware and segment strengths gives the same filtered samples as the segment by segment filter.</summary>
    /// <param name="vertical">Whether the edge is vertical.</param>
    /// <param name="strengthIndex">Which strengths the four segments have.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 0)]
    [Arguments(false, 1)]
    [Arguments(true, 1)]
    [Arguments(false, 2)]
    [Arguments(true, 2)]
    public async Task FilterEdge_GivesTheSameSamplesWithAndWithoutVectors(bool vertical, int strengthIndex)
    {
        var strengths = StrengthSets[strengthIndex];
        var withVectors = Filter(strengths, new(false, vertical, true), vertical);
        var withoutVectors = Filter(strengths, new(false, vertical, false), vertical);
        await Assert.That(withVectors.AsSpan().SequenceEqual(withoutVectors)).IsTrue();
        await Assert.That(withoutVectors.AsSpan().SequenceEqual(Plane())).IsFalse();
    }

    /// <summary>Makes a plane of noisy samples around a level.</summary>
    /// <returns>The plane.</returns>
    private static byte[] Plane()
    {
        var plane = new byte[Stride * Rows];
        for (var index = 0; index < plane.Length; index++)
        {
            plane[index] = (byte)(Level + ((index * Spread) % NoiseValues));
        }

        return plane;
    }

    /// <summary>Filters one edge of a new plane.</summary>
    /// <param name="strengths">The strengths of the four segments.</param>
    /// <param name="mode">What kind of edge it is.</param>
    /// <param name="vertical">Whether the edge is vertical.</param>
    /// <returns>The filtered plane.</returns>
    private static byte[] Filter(int[] strengths, H264EdgeMode mode, bool vertical)
    {
        var plane = Plane();
        var line = vertical ? new H264EdgeLine(1, Stride, SegmentLength) : new H264EdgeLine(Stride, 1, SegmentLength);
        H264Deblocking.FilterEdge(plane, Start, line, strengths, new(Threshold, Threshold, IndexA), mode);
        return plane;
    }
}
