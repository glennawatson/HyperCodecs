// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Selects the wire layout of a two-dimensional DDS texture.</summary>
public enum DdsEncoding
{
    /// <summary>Writes legacy mask-based RGBA8 with lossless colour and alpha.</summary>
    RedGreenBlueAlpha32 = 0,

    /// <summary>Writes legacy mask-based BGRA8 with lossless colour and alpha.</summary>
    BlueGreenRedAlpha32 = 1,

    /// <summary>Writes DX10 RGBA8 UNORM with straight alpha.</summary>
    RedGreenBlueAlpha32Dx10 = 2,

    /// <summary>Writes BC1 (DXT1) colour with one-bit alpha, thresholded at 128.</summary>
    Bc1 = 3,

    /// <summary>Writes BC2 (DXT3) colour with explicit four-bit alpha.</summary>
    Bc2 = 4,

    /// <summary>Writes BC3 (DXT5) colour with interpolated alpha.</summary>
    Bc3 = 5,

    /// <summary>Writes BC4 UNORM using the red channel only.</summary>
    Bc4Unsigned = 6,

    /// <summary>Writes BC4 SNORM using red biased so that 0 represents -1 and 255 represents +1.</summary>
    Bc4Signed = 7,

    /// <summary>Writes BC5 UNORM using the red and green channels only.</summary>
    Bc5Unsigned = 8,

    /// <summary>Writes BC5 SNORM using red and green biased so that 0 represents -1 and 255 represents +1.</summary>
    Bc5Signed = 9,

    /// <summary>Writes BC7 UNORM using one subset and mode 6's shared RGBA indices.</summary>
    Bc7 = 10,
}
