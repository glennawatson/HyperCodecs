// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The accuracy of resampled reference coordinates in H.263 Annex P.</summary>
public enum H263WarpPrecision
{
    /// <summary>Quantizes coordinates in steps of one sixteenth of a sample.</summary>
    SixteenthPixel = 0,

    /// <summary>Quantizes coordinates in steps of one half of a sample.</summary>
    HalfPixel = 1,
}
