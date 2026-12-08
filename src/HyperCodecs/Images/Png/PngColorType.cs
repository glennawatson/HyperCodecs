// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The component layout defined by the PNG IHDR colour type.</summary>
public enum PngColorType
{
    /// <summary>One grayscale sample per pixel.</summary>
    Grayscale = 0,

    /// <summary>Red, green, and blue samples per pixel.</summary>
    RedGreenBlue = 2,

    /// <summary>One palette index per pixel.</summary>
    Indexed = 3,

    /// <summary>Grayscale and straight alpha samples per pixel.</summary>
    GrayscaleAlpha = 4,

    /// <summary>Red, green, blue, and straight alpha samples per pixel.</summary>
    RedGreenBlueAlpha = 6,
}
