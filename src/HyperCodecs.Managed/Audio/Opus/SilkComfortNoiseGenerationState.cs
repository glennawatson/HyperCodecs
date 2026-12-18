// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>The comfort noise state of the SILK layer: a smoothed estimate of the background, which is played when a packet is lost.</summary>
internal sealed class SilkComfortNoiseGenerationState
{
    /// <summary>Gets the excitation samples the noise is made from, in Q14.</summary>
    internal int[] Excitation { get; } = new int[SilkConstants.MaximumFrameLength];

    /// <summary>Gets the smoothed line spectral frequencies of the background, in Q15.</summary>
    internal short[] SmoothedFrequencies { get; } = new short[SilkConstants.MaximumLinearPredictionOrder];

    /// <summary>Gets the state of the synthesis filter.</summary>
    internal int[] SynthesisState { get; } = new int[SilkConstants.MaximumLinearPredictionOrder];

    /// <summary>Gets or sets the smoothed gain of the background, in Q16.</summary>
    internal int SmoothedGainFixedPoint16 { get; set; }

    /// <summary>Gets or sets the seed of the generator that picks excitation samples.</summary>
    internal int RandomSeed { get; set; }

    /// <summary>Gets or sets the sampling rate the state is for, in kHz.</summary>
    internal int SampleRateKilohertz { get; set; }
}
