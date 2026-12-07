// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.IffIlbm;

/// <summary>The transparency technique stored in BMHD.</summary>
internal enum IlbmMask
{
    /// <summary>The image is opaque.</summary>
    None = 0,

    /// <summary>A mask plane follows the color planes of every scanline.</summary>
    Plane = 1,

    /// <summary>Every pixel matching the transparent index is transparent.</summary>
    TransparentIndex = 2,

    /// <summary>Only matching pixels connected to the border are transparent.</summary>
    Lasso = 3,
}
