// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks how the full engine reads the residual of a data partitioned slice whose partitions are missing.</summary>
public sealed class H264FullPartitionTests
{
    /// <summary>The identity of the frame being decoded.</summary>
    private const int CurrentIdentifier = 1;

    /// <summary>The number of levels of a 4x4 block.</summary>
    private const int BlockLevels = 16;

    /// <summary>Checks that a block of a macroblock whose partition is missing has no coefficients, for intra and for inter macroblocks.</summary>
    /// <param name="kind">The kind of the macroblock.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((int)H264FullKind.Intra4x4)]
    [Arguments((int)H264FullKind.Inter)]
    public async Task ReadResidualBlock_WithoutThePartition_HasNoCoefficients(int kind)
    {
        var slice = H264FullSliceFixture.NewSlice(H264FullSliceFixture.Sequence(false, false), H264FullSliceFixture.NewFrame(CurrentIdentifier, true, false), H264FullStructure.Frame, false);
        slice.Macroblock.Kind = (H264FullKind)kind;
        var entropy = new H264FullContextAdaptiveVariableLengthCoding();
        entropy.SetPartitions(null, null);
        var levels = new int[BlockLevels];
        Array.Fill(levels, 1);
        await Assert.That(entropy.ReadResidualBlock(slice, 0, 0, 0, 0, levels)).IsEqualTo(0);
        await Assert.That(Array.TrueForAll(levels, static level => level == 0)).IsTrue();
    }
}
