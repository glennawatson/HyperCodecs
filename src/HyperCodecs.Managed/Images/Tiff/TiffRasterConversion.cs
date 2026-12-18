// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Controls how a TIFF page converts samples to packed byte channels.</summary>
public enum TiffRasterConversion
{
    /// <summary>Rounds normalized channels, the unprofiled cyan-magenta-yellow-black approximation and restored straight colours to the nearest byte.</summary>
    Nearest = 0,

    /// <summary>Keeps the high byte of unsigned 16-bit samples, truncates cyan-magenta-yellow-black and straight-colour arithmetic, and preserves stored colour at zero alpha.</summary>
    Truncate = 1,
}
