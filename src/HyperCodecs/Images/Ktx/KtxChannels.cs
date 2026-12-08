// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Ktx;

/// <summary>The component order of an unpacked texel.</summary>
internal enum KtxChannels
{
    /// <summary>Red only.</summary>
    Red = 1,

    /// <summary>Red and green.</summary>
    RedGreen = 2,

    /// <summary>Red, green, and blue.</summary>
    RedGreenBlue = 3,

    /// <summary>Blue, green, and red.</summary>
    BlueGreenRed = 4,

    /// <summary>Red, green, blue, and alpha.</summary>
    RedGreenBlueAlpha = 5,

    /// <summary>Blue, green, red, and alpha.</summary>
    BlueGreenRedAlpha = 6,

    /// <summary>Alpha only.</summary>
    Alpha = 7,

    /// <summary>Luminance replicated to all color channels.</summary>
    Luminance = 8,

    /// <summary>Luminance and alpha.</summary>
    LuminanceAlpha = 9,
}
