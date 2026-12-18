// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The fixed property identifiers for a JPEG XL Modular decision.</summary>
internal enum JpegXlProperty
{
    /// <summary>The coded sample channel.</summary>
    Channel = 0,

    /// <summary>The numbered Modular stream.</summary>
    Stream = 1,

    /// <summary>The sample row.</summary>
    Row = 2,

    /// <summary>The sample column.</summary>
    Column = 3,

    /// <summary>The magnitude of the top neighbour.</summary>
    TopMagnitude = 4,

    /// <summary>The magnitude of the left neighbour.</summary>
    LeftMagnitude = 5,

    /// <summary>The top neighbour.</summary>
    Top = 6,

    /// <summary>The left neighbour.</summary>
    Left = 7,

    /// <summary>The left neighbour minus its unbounded gradient.</summary>
    PreviousGradientError = 8,

    /// <summary>The unbounded gradient at the current sample.</summary>
    Gradient = 9,

    /// <summary>The left neighbour minus the top-left neighbour.</summary>
    LeftToDiagonal = 10,

    /// <summary>The top-left neighbour minus the top neighbour.</summary>
    DiagonalToTop = 11,

    /// <summary>The top neighbour minus the top-right neighbour.</summary>
    TopToRight = 12,

    /// <summary>The top neighbour minus the second top neighbour.</summary>
    TopDifference = 13,

    /// <summary>The left neighbour minus the second left neighbour.</summary>
    LeftDifference = 14,

    /// <summary>The signed worst neighbouring error of the weighted predictor.</summary>
    WeightedError = 15,

    /// <summary>The start of the repeating four-property blocks for preceding channels.</summary>
    PreviousChannel = 16,
}
