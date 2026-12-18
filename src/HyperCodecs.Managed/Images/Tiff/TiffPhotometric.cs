// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The meanings of stored TIFF samples.</summary>
internal enum TiffPhotometric
{
    /// <summary>Zero represents white.</summary>
    WhiteIsZero = 0,

    /// <summary>Zero represents black.</summary>
    BlackIsZero = 1,

    /// <summary>Red, green and blue components.</summary>
    RedGreenBlue = 2,

    /// <summary>Indices into a red-green-blue color map.</summary>
    Palette = 3,

    /// <summary>One-bit coverage for another page.</summary>
    Mask = 4,

    /// <summary>Cyan, magenta, yellow and black inks.</summary>
    Separated = 5,

    /// <summary>Luma and two chroma components.</summary>
    LumaChroma = 6,

    /// <summary>Lightness and optional signed a* and b* components.</summary>
    CieLab = 8,
}
