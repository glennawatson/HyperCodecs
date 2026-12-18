// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The channel order of native 16-bit samples supplied to the PNG writer.</summary>
public enum Png16BitLayout
{
    /// <summary>One grayscale sample.</summary>
    Gray = 0,

    /// <summary>Grayscale followed by straight alpha.</summary>
    GrayAlpha = 1,

    /// <summary>Red, green, and blue.</summary>
    RedGreenBlue = 2,

    /// <summary>Red, green, blue, and straight alpha.</summary>
    RedGreenBlueAlpha = 3,
}
