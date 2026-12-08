// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The colour space declared for untransformed JPEG 2000 component samples.</summary>
public enum Jpeg2000ColorSpace : uint
{
    /// <summary>Uses the embedded ICC profile or infers grayscale, sRGB or JPX CMYK from the colour plane count.</summary>
    Automatic = 0,

    /// <summary>Four cyan, magenta, yellow and black ink planes (JPX only).</summary>
    CyanMagentaYellowBlack = 12,

    /// <summary>Three CIELab lightness and opponent-colour planes (JPX only).</summary>
    CieLab = 14,

    /// <summary>Red, green and blue planes in the IEC sRGB colour space.</summary>
    Srgb = 16,

    /// <summary>One luminance plane using the sRGB transfer function.</summary>
    Grayscale = 17,

    /// <summary>Three luma and chroma planes in the IEC sYCC colour space.</summary>
    Sycc = 18,

    /// <summary>Three extended-range sRGB planes using the PIMA 7667 offset (JPX only).</summary>
    ExtendedSrgb = 20,

    /// <summary>Three D50 reference-output RGB planes using ISO 22028-2 (JPX only).</summary>
    RommRedGreenBlue = 21,

    /// <summary>Three luma and chroma planes in the PIMA e-sYCC colour space (JPX only).</summary>
    ExtendedSycc = 24,
}
