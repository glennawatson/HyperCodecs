// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The packed sample layout used for exact-size image resampling.</summary>
public enum ImageResampleLayout
{
    /// <summary>RGB followed by straight alpha. Colors are weighted by alpha.</summary>
    RedGreenBlueAlpha8 = 0,

    /// <summary>One gray byte per pixel.</summary>
    Gray8 = 1,

    /// <summary>RGB with a fourth padding byte, resampled like the other bytes.</summary>
    RedGreenBlueUnused8 = 2,

    /// <summary>Premultiplied blue, green and red, followed by alpha.</summary>
    PremultipliedBlueGreenRedAlpha8 = 3,
}
