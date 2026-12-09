// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>How drawn premultiplied pixels combine with the pixels already in the destination.</summary>
public enum ImageBlendMode
{
    /// <summary>Replaces the destination pixels.</summary>
    Source = 0,

    /// <summary>Draws over the destination, which shows through in proportion to the drawn pixel's transparency.</summary>
    SourceOver = 1,

    /// <summary>Adds the drawn channels to the destination channels, stopping at 255.</summary>
    Plus = 2,
}
