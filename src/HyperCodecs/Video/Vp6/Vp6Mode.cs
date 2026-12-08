// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>The VP6 macroblock coding modes (table 4), numbered as the mode tree codes them.</summary>
internal enum Vp6Mode
{
    /// <summary>Copies the previous picture with no motion.</summary>
    InterNoVector = 0,

    /// <summary>Uses no prediction.</summary>
    Intra = 1,

    /// <summary>Predicts from the previous picture with a coded vector.</summary>
    InterDelta = 2,

    /// <summary>Predicts from the previous picture with the nearest neighbour's vector.</summary>
    InterNearest = 3,

    /// <summary>Predicts from the previous picture with the second neighbour's vector.</summary>
    InterNear = 4,

    /// <summary>Copies the golden picture with no motion.</summary>
    GoldenNoVector = 5,

    /// <summary>Predicts from the golden picture with a coded vector.</summary>
    GoldenDelta = 6,

    /// <summary>Predicts each luma block from the previous picture with its own vector.</summary>
    InterFourVectors = 7,

    /// <summary>Predicts from the golden picture with the nearest neighbour's vector.</summary>
    GoldenNearest = 8,

    /// <summary>Predicts from the golden picture with the second neighbour's vector.</summary>
    GoldenNear = 9,
}
