// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Selects how an H.263 intra block predicts transform coefficients.</summary>
public enum H263IntraPrediction
{
    /// <summary>Uses the ordinary intra block syntax without coefficient prediction.</summary>
    Disabled = 0,

    /// <summary>Predicts the constant coefficient from the available neighbors.</summary>
    ConstantCoefficient = 1,

    /// <summary>Predicts the first coefficient row from the block above.</summary>
    FromAbove = 2,

    /// <summary>Predicts the first coefficient column from the block to the left.</summary>
    FromLeft = 3,
}
