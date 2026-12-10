// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>How the colours lost when mapping to a palette are spread out.</summary>
public enum ImageDither
{
    /// <summary>Each pixel takes its nearest palette colour.</summary>
    None = 0,

    /// <summary>Each pixel's error is passed to its neighbours to the right and below, row by row in alternating directions.</summary>
    FloydSteinberg = 1,

    /// <summary>A fixed 4 by 4 threshold pattern nudges each pixel before it is mapped, which keeps no state between pixels.</summary>
    Ordered = 2,
}
