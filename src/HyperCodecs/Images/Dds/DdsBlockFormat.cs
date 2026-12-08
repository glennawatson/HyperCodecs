// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Identifies the block compression and channel interpretation.</summary>
internal enum DdsBlockFormat
{
    /// <summary>The pixels are not block compressed.</summary>
    None = 0,

    /// <summary>BC1 with one-bit transparency.</summary>
    Bc1 = 1,

    /// <summary>BC1 with an opaque black entry in three-colour mode.</summary>
    Bc1RedGreenBlue = 2,

    /// <summary>BC2 with explicit alpha.</summary>
    Bc2 = 3,

    /// <summary>BC3 with interpolated alpha.</summary>
    Bc3 = 4,

    /// <summary>BC4 with one unsigned channel.</summary>
    Bc4Unsigned = 5,

    /// <summary>BC4 with one signed channel.</summary>
    Bc4Signed = 6,

    /// <summary>BC5 with two unsigned channels.</summary>
    Bc5Unsigned = 7,

    /// <summary>BC5 with two signed channels.</summary>
    Bc5Signed = 8,

    /// <summary>BC7 with unsigned RGBA endpoints.</summary>
    Bc7 = 9,
}
