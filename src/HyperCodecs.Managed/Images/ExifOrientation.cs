// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Identifies the display position of the first stored pixel.</summary>
public enum ExifOrientation
{
    /// <summary>No image orientation is available.</summary>
    None = 0,

    /// <summary>The first pixel is top left, with no transform.</summary>
    TopLeft = 1,

    /// <summary>The first pixel is top right, with columns reversed.</summary>
    TopRight = 2,

    /// <summary>The first pixel is bottom right, with both axes reversed.</summary>
    BottomRight = 3,

    /// <summary>The first pixel is bottom left, with rows reversed.</summary>
    BottomLeft = 4,

    /// <summary>The first pixel is top left, with axes transposed.</summary>
    LeftTop = 5,

    /// <summary>The first pixel is top right, with a clockwise quarter-turn.</summary>
    RightTop = 6,

    /// <summary>The first pixel is bottom right, with axes transposed and reversed.</summary>
    RightBottom = 7,

    /// <summary>The first pixel is bottom left, with a counterclockwise quarter-turn.</summary>
    LeftBottom = 8,
}
