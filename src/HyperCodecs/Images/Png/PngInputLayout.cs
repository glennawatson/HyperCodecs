// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The 8-bit sample order in each pixel passed to the PNG encoder.</summary>
public enum PngInputLayout
{
    /// <summary>One grayscale sample.</summary>
    Gray8 = 0,

    /// <summary>Grayscale followed by straight alpha.</summary>
    GrayAlpha8 = 1,

    /// <summary>Red, green, and blue.</summary>
    RedGreenBlue24 = 2,

    /// <summary>Red, green, blue, and straight alpha.</summary>
    RedGreenBlueAlpha8 = 3,

    /// <summary>Blue, green, red, and alpha, with the colour samples multiplied by alpha.</summary>
    PremultipliedBlueGreenRedAlpha8 = 4,

    /// <summary>Blue, green, red, and an ignored byte, with no alpha in the output.</summary>
    BlueGreenRedUnused8 = 5,
}
