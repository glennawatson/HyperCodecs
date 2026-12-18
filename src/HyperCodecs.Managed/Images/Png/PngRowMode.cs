// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>How reconstructed PNG samples affect the destination.</summary>
internal enum PngRowMode
{
    /// <summary>Replaces the destination samples.</summary>
    Copy = 0,

    /// <summary>Composites straight-alpha samples over the destination.</summary>
    Over = 1,

    /// <summary>Validates the frame without displaying its pixels.</summary>
    Validate = 2,

    /// <summary>Writes the original channel samples or palette indices.</summary>
    Packed = 3,

    /// <summary>Writes one opaque grayscale byte per sample.</summary>
    Gray8 = 4,

    /// <summary>Writes opaque red, green and blue bytes.</summary>
    RedGreenBlue24 = 5,

    /// <summary>Writes blue, green, red and straight alpha.</summary>
    BlueGreenRedAlpha32 = 6,
}
