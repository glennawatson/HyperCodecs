// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>A two-by-two Bayer filter repeat, read across each row from the active image's top left.</summary>
public enum DngBayerPattern
{
    /// <summary>Red-green in the first row and green-blue in the second.</summary>
    Rggb = 0,

    /// <summary>Blue-green in the first row and green-red in the second.</summary>
    Bggr = 1,

    /// <summary>Green-red in the first row and blue-green in the second.</summary>
    Grbg = 2,

    /// <summary>Green-blue in the first row and red-green in the second.</summary>
    Gbrg = 3,
}
