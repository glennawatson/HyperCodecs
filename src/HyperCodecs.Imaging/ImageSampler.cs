// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>How a transform reads the source between pixel centres.</summary>
public enum ImageSampler
{
    /// <summary>The nearest pixel: fastest, with hard edges.</summary>
    Nearest = 0,

    /// <summary>A straight-line blend of the four nearest pixels.</summary>
    Bilinear = 1,

    /// <summary>A Catmull-Rom curve through the sixteen nearest pixels: sharper than bilinear.</summary>
    Bicubic = 2,
}
