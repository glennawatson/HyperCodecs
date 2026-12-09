// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mp2;

/// <summary>The buffers a layer 1 or 2 frame is read into. The decoder owns one and hands it to the readers, so a frame allocates nothing.</summary>
internal sealed class Mp2FrameState
{
    /// <summary>Gets the allocation code of each subband of each channel: 32 for each channel.</summary>
    internal byte[] Allocation { get; } = new byte[Mp2Tables.MostChannels * Mp2Tables.Subbands];

    /// <summary>Gets the scale factor selection code of each subband of each channel, which layer 2 uses to share scale factors between parts.</summary>
    internal byte[] ScalefactorSelection { get; } = new byte[Mp2Tables.MostChannels * Mp2Tables.Subbands];

    /// <summary>Gets the scale factor indexes: three for each subband of each channel, one for each part of a layer 2 frame.</summary>
    internal byte[] Scalefactors { get; } = new byte[Mp2Tables.MostChannels * Mp2Tables.Subbands * Mp2Tables.Parts];

    /// <summary>Gets the gain of each subband of each channel in layer 1: the scale factor over the number of steps of the quantizer.</summary>
    internal float[] Gains { get; } = new float[Mp2Tables.MostChannels * Mp2Tables.Subbands];

    /// <summary>Gets the subband samples: for each channel 32 for each time step.</summary>
    internal float[] Samples { get; } = new float[Mp2Tables.MostChannels * Mp2Tables.ChannelSamples];

    /// <summary>Gets the three whole number codes of a group of samples.</summary>
    internal int[] Codes { get; } = new int[Mp2Tables.GroupSteps];

    /// <summary>Gets or sets the allocation table of the frame, which is 0 for layer 1.</summary>
    internal int Table { get; set; }

    /// <summary>Gets or sets the number of subbands the frame codes.</summary>
    internal int SubbandLimit { get; set; }

    /// <summary>Gets or sets the first subband whose samples the channels share, which is the subband limit when no subbands are shared.</summary>
    internal int Bound { get; set; }
}
