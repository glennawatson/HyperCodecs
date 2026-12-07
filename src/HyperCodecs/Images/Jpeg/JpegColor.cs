// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The interpretation of the JPEG component samples.</summary>
internal enum JpegColor
{
    /// <summary>A single grayscale component.</summary>
    Gray = 0,

    /// <summary>Three direct RGB components.</summary>
    Rgb = 1,

    /// <summary>Three full-range JFIF luma and chroma components.</summary>
    YCbCr = 2,

    /// <summary>Four non-inverted CMYK components.</summary>
    Cmyk = 3,

    /// <summary>Four inverted CMYK components in an Adobe JPEG.</summary>
    AdobeCmyk = 4,

    /// <summary>Four Adobe YCCK components.</summary>
    Ycck = 5,

    /// <summary>A grayscale surface whose zero sample represents white.</summary>
    WhiteIsZero = 6,
}
