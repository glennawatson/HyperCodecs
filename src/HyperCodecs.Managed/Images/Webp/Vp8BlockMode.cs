// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The prediction mode of a macroblock or luma subblock.</summary>
internal enum Vp8BlockMode
{
    /// <summary>Average the top and left neighbors.</summary>
    AveragePredictionMode = 0,

    /// <summary>Propagate sample differences from the top and left.</summary>
    TrueMotion = 1,

    /// <summary>Predict columns from the top neighbor.</summary>
    Vertical = 2,

    /// <summary>Predict rows from the left neighbor.</summary>
    Horizontal = 3,

    /// <summary>Predict on diagonals running down-left.</summary>
    DownLeft = 4,

    /// <summary>Predict on diagonals running down-right.</summary>
    DownRight = 5,

    /// <summary>Predict vertically with a rightward slope.</summary>
    VerticalRight = 6,

    /// <summary>Predict vertically with a leftward slope.</summary>
    VerticalLeft = 7,

    /// <summary>Predict horizontally with a downward slope.</summary>
    HorizontalDown = 8,

    /// <summary>Predict horizontally with an upward slope.</summary>
    HorizontalUp = 9,

    /// <summary>Predict every luma subblock separately.</summary>
    Subblocks = 10,
}
