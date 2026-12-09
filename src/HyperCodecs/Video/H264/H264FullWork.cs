// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The scratch memory the full decoder reuses for every macroblock, so decoding a packet does not allocate.</summary>
internal sealed class H264FullWork
{
    /// <summary>The samples of a reference block with the border the interpolation filter needs: 21 by 21.</summary>
    internal const int ReferenceBlockSamples = 21 * 21;

    /// <summary>Gets the neighbouring samples of the block being predicted.</summary>
    internal H264FullEdge Edge { get; } = new();

    /// <summary>Gets the residual of a 4x4 block.</summary>
    internal int[] Block4x4 { get; } = new int[H264FullTables.BlockSize * H264FullTables.BlockSize];

    /// <summary>Gets the residual of an 8x8 block.</summary>
    internal int[] Block8x8 { get; } = new int[H264FullTables.BigBlockSamples];

    /// <summary>Gets the residual of the macroblock in one colour plane.</summary>
    internal int[] Plane { get; } = new int[H264FullMacroblock.PlaneSamples];

    /// <summary>Gets the average levels of the blocks of a colour plane after their transform.</summary>
    internal int[] Averages { get; } = new int[H264FullMacroblock.Samples4x4];

    /// <summary>Gets the prediction of list 0 and list 1 for a partition, 256 samples each.</summary>
    internal int[][] Predictions { get; } = [new int[H264FullMacroblock.PlaneSamples], new int[H264FullMacroblock.PlaneSamples]];

    /// <summary>Gets the reference block with its border, which the interpolation reads.</summary>
    internal int[] Reference { get; } = new int[ReferenceBlockSamples];

    /// <summary>Gets the half sample values between rows the interpolation computes.</summary>
    internal int[] Middle { get; } = new int[ReferenceBlockSamples];
}
