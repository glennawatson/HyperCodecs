// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The sample arithmetic used when reducing a block of pixels.</summary>
internal enum ImageAreaFilter
{
    /// <summary>Averages unmodified single-byte samples.</summary>
    ByteGray = 0,

    /// <summary>Averages grayscale in linear light.</summary>
    LinearGray = 1,

    /// <summary>Averages unmodified four-byte samples.</summary>
    BytePacked = 2,

    /// <summary>Averages the stored color bytes with straight-alpha weighting.</summary>
    ByteRedGreenBlueAlpha = 3,

    /// <summary>Averages straight RGBA in linear light.</summary>
    LinearRedGreenBlueAlpha = 4,

    /// <summary>Averages premultiplied BGRA in linear light.</summary>
    LinearPremultiplied = 5,
}
