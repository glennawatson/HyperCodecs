// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Bmp;

/// <summary>The packed output format selected from the bitmap palette and channel masks.</summary>
public enum BmpRasterFormat
{
    /// <summary>One bit per pixel, most significant bit first, with one meaning white.</summary>
    Bilevel1 = 0,

    /// <summary>Three consecutive red, green, and blue bytes per pixel.</summary>
    RedGreenBlue24 = 1,

    /// <summary>Four consecutive blue, green, red, and straight-alpha bytes per pixel.</summary>
    BlueGreenRedAlpha32 = 2,
}
