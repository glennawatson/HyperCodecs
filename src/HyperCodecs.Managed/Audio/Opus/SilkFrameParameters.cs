// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>The prediction and gain parameters of a SILK frame, worked out from its indices.</summary>
internal sealed class SilkFrameParameters
{
    /// <summary>Gets the pitch lag of each subframe.</summary>
    internal int[] PitchLags { get; } = new int[SilkConstants.MaximumSubframes];

    /// <summary>Gets the gain of each subframe, in Q16.</summary>
    internal int[] Gains { get; } = new int[SilkConstants.MaximumSubframes];

    /// <summary>Gets the short-term prediction filters, in Q12: one for the first half of the frame then one for the second.</summary>
    internal short[] Predictors { get; } = new short[SilkConstants.Pair * SilkConstants.MaximumLinearPredictionOrder];

    /// <summary>Gets the long-term prediction filter of each subframe, in Q14.</summary>
    internal short[] LongTermPredictionCoefficients { get; } = new short[SilkConstants.LongTermPredictionOrder * SilkConstants.MaximumSubframes];

    /// <summary>Gets or sets the scale of the long-term prediction, in Q14.</summary>
    internal int LongTermPredictionScaleFixedPoint14 { get; set; }
}
