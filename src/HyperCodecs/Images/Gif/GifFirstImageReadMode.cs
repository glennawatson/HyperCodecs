// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Gif;

/// <summary>Chooses the validation and recovery rules for importing a GIF's first image.</summary>
public enum GifFirstImageReadMode
{
    /// <summary>Requires a valid image rectangle, palette indices and complete LZW stream.</summary>
    Strict = 0,

    /// <summary>Clips the image to the screen, clamps palette indices and fills missing pixels with palette entry zero.</summary>
    PdfCompatible = 1,
}
