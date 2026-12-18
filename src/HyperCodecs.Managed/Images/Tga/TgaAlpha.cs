// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tga;

/// <summary>How stored TGA attribute bits are interpreted in RGBA output.</summary>
internal enum TgaAlpha
{
    /// <summary>Ignores the attribute bits and uses fully opaque alpha.</summary>
    Opaque = 0,

    /// <summary>Copies the stored attribute bits as straight alpha.</summary>
    Straight = 1,

    /// <summary>Converts the stored premultiplied colour to straight alpha.</summary>
    Premultiplied = 2,
}
