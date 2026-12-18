// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>The arrays the synthesis of a SILK frame works in, kept so no frame has to allocate them.</summary>
internal sealed class SilkSynthesisScratch
{
    /// <summary>Gets the whitened past output, which the long-term prediction reads.</summary>
    internal short[] Whitened { get; } = new short[SilkConstants.MaximumFrameLength];

    /// <summary>Gets the whitened past output and the excitation of this frame, scaled to Q15.</summary>
    internal int[] LongTermState { get; } = new int[SilkConstants.Pair * SilkConstants.MaximumFrameLength];

    /// <summary>Gets the residual of a subframe, in Q14.</summary>
    internal int[] Residual { get; } = new int[SilkConstants.MaximumSubframeLength];

    /// <summary>Gets the state of the short-term prediction filter followed by a subframe of its output, in Q14.</summary>
    internal int[] ShortTermState { get; } = new int[SilkConstants.MaximumSubframeLength + SilkConstants.MaximumLinearPredictionOrder];

    /// <summary>Gets the pulses of a frame, rounded up to a whole shell block.</summary>
    internal int[] Pulses { get; } = new int[SilkConstants.MaximumFrameLength + SilkConstants.ShellBlockLength];
}
