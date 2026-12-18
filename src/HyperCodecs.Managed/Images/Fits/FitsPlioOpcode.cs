// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The line-list instructions in FITS Tiled Image Compression Convention section 6.3.</summary>
internal enum FitsPlioOpcode
{
    /// <summary>Writes a run of zeros.</summary>
    Zero = 0,

    /// <summary>Sets the current level using two words.</summary>
    Set = 1,

    /// <summary>Raises the current level.</summary>
    Raise = 2,

    /// <summary>Lowers the current level.</summary>
    Lower = 3,

    /// <summary>Writes a run at the current level.</summary>
    Repeat = 4,

    /// <summary>Writes zeros followed by one pixel at the current level.</summary>
    Point = 5,

    /// <summary>Raises the current level and writes one pixel.</summary>
    RaiseAndWrite = 6,

    /// <summary>Lowers the current level and writes one pixel.</summary>
    LowerAndWrite = 7,
}
