// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The packed sample layout used for area reduction.</summary>
public enum ImageAreaLayout
{
    /// <summary>Eight-bit sRGB channels followed by straight alpha, in RGBA order.</summary>
    RedGreenBlueAlpha8 = 0,

    /// <summary>Eight-bit sRGB channels premultiplied by alpha, in BGRA order.</summary>
    PremultipliedBlueGreenRedAlpha8 = 1,

    /// <summary>One eight-bit sRGB gray value per pixel.</summary>
    Gray8 = 2,

    /// <summary>One eight-bit linear coverage value per pixel.</summary>
    Coverage8 = 3,
}
