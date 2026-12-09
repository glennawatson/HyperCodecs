// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a shape of stereo test sound that steers the FLAC encoder to a particular way of coding it.</summary>
public enum EncoderSignal
{
    /// <summary>Both channels are silent.</summary>
    Silence = 0,

    /// <summary>Each channel is one value.</summary>
    Constant = 1,

    /// <summary>The low eight bits of every sample are zero.</summary>
    WastedBits = 2,

    /// <summary>The right channel is the left.</summary>
    IdenticalChannels = 3,

    /// <summary>The right channel is the left turned upside down.</summary>
    OppositeChannels = 4,

    /// <summary>Only the left channel has sound.</summary>
    RightSilent = 5,

    /// <summary>Only the right channel has sound.</summary>
    LeftSilent = 6,

    /// <summary>Both channels jump between the largest and smallest sample.</summary>
    FullScaleSquare = 7,
}
