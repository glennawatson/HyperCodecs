// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Controls the colour transform of a PDF DCTDecode stream when no Adobe marker overrides it.</summary>
public enum JpegPdfColorTransform
{
    /// <summary>Converts three-component frames and leaves other frames unchanged.</summary>
    Automatic = -1,

    /// <summary>Leaves the reconstructed components unchanged.</summary>
    None = 0,

    /// <summary>Converts YCbCr to RGB or YCbCrK to CMYK.</summary>
    Convert = 1,
}
