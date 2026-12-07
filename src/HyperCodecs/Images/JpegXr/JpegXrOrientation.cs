// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>The display transforms in T.832 Table 21.</summary>
internal enum JpegXrOrientation
{
    /// <summary>Keeps both axes in their stored order.</summary>
    Identity = 0,

    /// <summary>Reverses the order of the rows.</summary>
    FlipVertical = 1,

    /// <summary>Reverses the order of the columns.</summary>
    FlipHorizontal = 2,

    /// <summary>Reverses both axes.</summary>
    FlipBoth = 3,

    /// <summary>Rotates clockwise by 90 degrees.</summary>
    Rotate = 4,

    /// <summary>Rotates clockwise and reverses the resulting row order.</summary>
    RotateVertical = 5,

    /// <summary>Rotates clockwise and reverses the resulting column order.</summary>
    RotateHorizontal = 6,

    /// <summary>Rotates clockwise and reverses both resulting axes.</summary>
    RotateBoth = 7,
}
