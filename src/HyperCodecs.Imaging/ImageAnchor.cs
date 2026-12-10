// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>Where content sits in a larger space, or which part of larger content is kept.</summary>
public enum ImageAnchor
{
    /// <summary>The middle on both axes.</summary>
    Center = 0,

    /// <summary>The top left corner.</summary>
    TopLeft = 1,

    /// <summary>The middle of the top edge.</summary>
    Top = 2,

    /// <summary>The top right corner.</summary>
    TopRight = 3,

    /// <summary>The middle of the left edge.</summary>
    Left = 4,

    /// <summary>The middle of the right edge.</summary>
    Right = 5,

    /// <summary>The bottom left corner.</summary>
    BottomLeft = 6,

    /// <summary>The middle of the bottom edge.</summary>
    Bottom = 7,

    /// <summary>The bottom right corner.</summary>
    BottomRight = 8,
}
