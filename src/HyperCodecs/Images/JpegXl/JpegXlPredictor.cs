// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The supported integer JPEG XL Modular predictors.</summary>
internal enum JpegXlPredictor
{
    /// <summary>Predicts zero.</summary>
    Zero = 0,

    /// <summary>Predicts the previous sample in the row.</summary>
    Left = 1,

    /// <summary>Predicts the sample in the previous row.</summary>
    Top = 2,

    /// <summary>Averages the left and top neighbours.</summary>
    AverageLeftTop = 3,

    /// <summary>Chooses the closer of the left and top neighbours to the gradient.</summary>
    Select = 4,

    /// <summary>Predicts a gradient clamped to its left and top neighbours.</summary>
    Gradient = 5,

    /// <summary>Combines several predictors according to their recent error.</summary>
    Weighted = 6,

    /// <summary>Predicts the top-right neighbour.</summary>
    TopRight = 7,

    /// <summary>Predicts the top-left neighbour.</summary>
    TopLeft = 8,

    /// <summary>Predicts the second left neighbour.</summary>
    LeftLeft = 9,

    /// <summary>Averages the left and top-left neighbours.</summary>
    AverageLeftDiagonal = 10,

    /// <summary>Averages the top-left and top neighbours.</summary>
    AverageDiagonalTop = 11,

    /// <summary>Averages the top and top-right neighbours.</summary>
    AverageTopRight = 12,

    /// <summary>Predicts using a weighted average of the surrounding neighbours.</summary>
    AverageSurround = 13,
}
