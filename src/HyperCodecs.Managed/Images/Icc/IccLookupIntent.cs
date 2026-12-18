// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Selects a rendering intent for an ICC lookup in either direction.</summary>
public enum IccLookupIntent
{
    /// <summary>Uses the profile's perceptual transform (A2B0 or B2A0).</summary>
    Perceptual = 0,

    /// <summary>Uses media-relative colorimetry (A2B1 or B2A1), falling back to the perceptual lookup.</summary>
    RelativeColorimetric = 1,

    /// <summary>Uses the saturation transform (A2B2 or B2A2), falling back to the perceptual lookup.</summary>
    Saturation = 2,

    /// <summary>Uses relative colorimetry and preserves the media white point.</summary>
    AbsoluteColorimetric = 3,
}
