// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A short-term reference picture set the tests write, either coded directly or predicted from an earlier set.</summary>
internal sealed class H265TestReferencePictureSet
{
    /// <summary>Gets or sets a value indicating whether the set is predicted from an earlier one.</summary>
    internal bool Predicted { get; set; }

    /// <summary>Gets or sets how far back the set it is predicted from lies, less one; only a set in a slice header codes it.</summary>
    internal int DeltaIndexMinus1 { get; set; }

    /// <summary>Gets or sets a value indicating whether the offset of a predicted set is negative.</summary>
    internal bool NegativeSign { get; set; }

    /// <summary>Gets or sets the size of the offset of a predicted set, less one.</summary>
    internal int OffsetMinus1 { get; set; }

    /// <summary>Gets or sets the used flag of each entry of the set a predicted set comes from, and then of the offset.</summary>
    internal bool[] Used { get; init; } = [];

    /// <summary>Gets or sets the flags that say whether an unused entry of the source set is kept.</summary>
    internal bool[] UseDelta { get; init; } = [];

    /// <summary>Gets or sets the distances of the earlier pictures, each less the one before, minus one.</summary>
    internal int[] EarlierStepsMinus1 { get; init; } = [];

    /// <summary>Gets or sets the used flags of the earlier pictures.</summary>
    internal bool[] EarlierUsed { get; init; } = [];

    /// <summary>Gets or sets the distances of the later pictures, each less the one before, minus one.</summary>
    internal int[] LaterStepsMinus1 { get; init; } = [];

    /// <summary>Gets or sets the used flags of the later pictures.</summary>
    internal bool[] LaterUsed { get; init; } = [];

    /// <summary>Writes the set.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="index">The number of the set; a set in a slice header uses the count of the sets in the sequence parameter set.</param>
    /// <param name="count">The number of sets in the sequence parameter set.</param>
    internal void Write(H264BitWriter bits, int index, int count)
    {
        if (index != 0)
        {
            bits.WriteFlag(Predicted);
        }

        if (index != 0 && Predicted)
        {
            WritePredicted(bits, index, count);
            return;
        }

        bits.WriteUnsignedExponentialGolomb((uint)EarlierStepsMinus1.Length);
        bits.WriteUnsignedExponentialGolomb((uint)LaterStepsMinus1.Length);
        WriteDirect(bits, EarlierStepsMinus1, EarlierUsed);
        WriteDirect(bits, LaterStepsMinus1, LaterUsed);
    }

    /// <summary>Writes the distances and used flags of one side.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="steps">The steps.</param>
    /// <param name="used">The used flags.</param>
    private static void WriteDirect(H264BitWriter bits, int[] steps, bool[] used)
    {
        for (var index = 0; index < steps.Length; index++)
        {
            bits.WriteUnsignedExponentialGolomb((uint)steps[index]);
            bits.WriteFlag(used[index]);
        }
    }

    /// <summary>Writes a set predicted from an earlier one.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="index">The number of the set.</param>
    /// <param name="count">The number of sets in the sequence parameter set.</param>
    private void WritePredicted(H264BitWriter bits, int index, int count)
    {
        if (index == count)
        {
            bits.WriteUnsignedExponentialGolomb((uint)DeltaIndexMinus1);
        }

        bits.WriteFlag(NegativeSign);
        bits.WriteUnsignedExponentialGolomb((uint)OffsetMinus1);
        for (var entry = 0; entry < Used.Length; entry++)
        {
            bits.WriteFlag(Used[entry]);
            if (!Used[entry])
            {
                bits.WriteFlag(UseDelta[entry]);
            }
        }
    }
}
