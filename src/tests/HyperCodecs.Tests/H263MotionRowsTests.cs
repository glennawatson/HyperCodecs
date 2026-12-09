// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector, SSE2 and scalar paths of the H.263 row helpers give identical output.</summary>
public sealed class H263MotionRowsTests
{
    /// <summary>The seed for the generated planes.</summary>
    private const int Seed = 515;

    /// <summary>The rows the reference needs so a vertical neighbour is always present.</summary>
    private const int ReferenceRows = 3;

    /// <summary>The seed offset for each vertical fraction.</summary>
    private const int RowSeedStep = 2;

    /// <summary>Checks that the SSE2 and generic vector paths predict and score the same rows.</summary>
    /// <param name="halfColumn">One for horizontal interpolation or zero.</param>
    /// <param name="halfRow">One for vertical interpolation or zero.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    /// <param name="narrow">Whether the row has eight samples.</param>
    /// <returns>The comparison.</returns>
    [Test]
    [Arguments(0, 0, false, false)]
    [Arguments(1, 0, false, false)]
    [Arguments(0, 1, false, true)]
    [Arguments(1, 1, false, false)]
    [Arguments(1, 0, true, true)]
    [Arguments(0, 1, true, false)]
    [Arguments(1, 1, true, true)]
    public async Task PredictAndAbsoluteError_Sse2AndGeneric_ProduceTheSameValues(int halfColumn, int halfRow, bool roundsDown, bool narrow)
    {
        var samples = narrow ? Vector64<byte>.Count : Vector128<byte>.Count;
        var stride = samples + 1;
        var reference = new byte[stride * ReferenceRows];
        var source = new byte[samples];
        var random = new SeededRandom(Seed + halfColumn + (halfRow * RowSeedStep));
        random.NextBytes(reference);
        random.NextBytes(source);
        var generic = H263MotionRows.Predict(reference, 1 - halfColumn, halfColumn, halfRow * stride, roundsDown, narrow, useSse2: false);
        var genericError = H263MotionRows.AbsoluteError(source, generic, useSse2: false);
        if (!Sse2.IsSupported)
        {
            await Assert.That(genericError).IsGreaterThanOrEqualTo(0);
            return;
        }

        var sse2 = H263MotionRows.Predict(reference, 1 - halfColumn, halfColumn, halfRow * stride, roundsDown, narrow, useSse2: true);
        await Assert.That(sse2).IsEqualTo(generic);
        await Assert.That(H263MotionRows.AbsoluteError(source, sse2, useSse2: true)).IsEqualTo(genericError);
    }
}
