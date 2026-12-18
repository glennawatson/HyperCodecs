// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Identifies the alpha convention in DDS_HEADER_DXT10 or a legacy four-character code.</summary>
internal enum DdsAlphaMode
{
    /// <summary>Uses the format default, straight alpha where present.</summary>
    Unknown = 0,

    /// <summary>Stores straight alpha.</summary>
    Straight = 1,

    /// <summary>Stores RGB multiplied by alpha.</summary>
    Premultiplied = 2,

    /// <summary>Disregards stored alpha.</summary>
    Opaque = 3,

    /// <summary>Uses the fourth channel for something other than opacity.</summary>
    Custom = 4,
}
