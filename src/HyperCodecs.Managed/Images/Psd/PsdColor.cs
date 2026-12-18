// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Psd;

/// <summary>The colour interpretation of a Photoshop composite.</summary>
internal enum PsdColor
{
    /// <summary>One-bit black and white.</summary>
    Bitmap = 0,

    /// <summary>Grayscale intensity.</summary>
    Gray = 1,

    /// <summary>An index into three 256-byte palette planes.</summary>
    Indexed = 2,

    /// <summary>Red, green and blue samples.</summary>
    RedGreenBlue = 3,

    /// <summary>Inverted cyan, magenta, yellow and black samples.</summary>
    CyanMagentaYellowBlack = 4,

    /// <summary>Channels without a standard composite colour space.</summary>
    Multichannel = 7,

    /// <summary>Grayscale with separate proprietary ink curves.</summary>
    Duotone = 8,

    /// <summary>CIE L*, a* and b*.</summary>
    Lab = 9,
}
