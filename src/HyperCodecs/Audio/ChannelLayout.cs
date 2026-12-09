// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Audio;

/// <summary>Says what the channels of decoded sound are, where the channel count alone does not.</summary>
public enum ChannelLayout
{
    /// <summary>The usual file order for the channel count. Four channels are left, right, rear left and rear right.</summary>
    Standard = 0,

    /// <summary>Four channels that are left, right, centre and rear centre, as AAC channel configuration 4 has them.</summary>
    CentreAndRearCentre = 1,
}
