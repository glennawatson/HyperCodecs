// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The packed output layout selected from a PNG image's colour type and transparency.</summary>
public enum PngRasterFormat
{
    /// <summary>Byte-aligned one-bit rows, most significant bit first, with one meaning white.</summary>
    Bilevel1 = 0,

    /// <summary>One grayscale byte per pixel, with zero meaning black.</summary>
    Gray8 = 1,

    /// <summary>Three consecutive red, green and blue bytes per pixel.</summary>
    RedGreenBlue24 = 2,

    /// <summary>Four consecutive blue, green, red and straight-alpha bytes per pixel.</summary>
    BlueGreenRedAlpha32 = 3,
}
