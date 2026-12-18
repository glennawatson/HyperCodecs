// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>How a drawn image is sampled when its size changes.</summary>
public enum ImageSampling
{
    /// <summary>Takes the source pixel whose centre is nearest, which keeps hard edges.</summary>
    Nearest = 0,

    /// <summary>Mixes the four nearest source pixels, extending the edges of the source rectangle.</summary>
    Bilinear = 1,
}
