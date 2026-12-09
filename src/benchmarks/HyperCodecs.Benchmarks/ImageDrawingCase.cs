// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Benchmarks;

/// <summary>The shape of a measured image draw.</summary>
public enum ImageDrawingCase
{
    /// <summary>The source lands at its own size, fully opaque, so its rows combine with the frame directly.</summary>
    Unscaled = 0,

    /// <summary>The source lands at its own size with an opacity below 255.</summary>
    Faded = 1,

    /// <summary>The source is enlarged with nearest sampling.</summary>
    NearestScaled = 2,

    /// <summary>The source is enlarged with bilinear sampling.</summary>
    BilinearScaled = 3,
}
