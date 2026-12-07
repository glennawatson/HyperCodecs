// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The VP8L predictor defined for a block of pixels.</summary>
internal enum WebpPredictionMode
{
    /// <summary>Predicts opaque black.</summary>
    Black = 0,

    /// <summary>Predicts the left pixel.</summary>
    Left = 1,

    /// <summary>Predicts the top pixel.</summary>
    Top = 2,

    /// <summary>Predicts the top-right pixel.</summary>
    TopRight = 3,

    /// <summary>Predicts the top-left pixel.</summary>
    TopLeft = 4,

    /// <summary>Predicts the average of top and the average of left and top-right.</summary>
    TopAndLeftTopRight = 5,

    /// <summary>Predicts the average of left and top-left.</summary>
    LeftAndTopLeft = 6,

    /// <summary>Predicts the average of left and top.</summary>
    LeftAndTop = 7,

    /// <summary>Predicts the average of top-left and top.</summary>
    TopLeftAndTop = 8,

    /// <summary>Predicts the average of top and top-right.</summary>
    TopAndTopRight = 9,

    /// <summary>Predicts the average of two neighbor pairs.</summary>
    FourNeighbors = 10,

    /// <summary>Selects the closest left or top neighbor.</summary>
    Select = 11,

    /// <summary>Adds top to left and subtracts top-left, clamping each channel.</summary>
    ClampFull = 12,

    /// <summary>Uses the contribution from top-left at half strength.</summary>
    ClampHalf = 13,
}
