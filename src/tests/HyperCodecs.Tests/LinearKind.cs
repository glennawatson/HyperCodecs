// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a kind of linear predictor a test writes.</summary>
public enum LinearKind
{
    /// <summary>A predictor of order two, which has its own loop.</summary>
    OrderTwo = 0,

    /// <summary>A predictor of order three, which uses the general loop.</summary>
    OrderThree = 1,

    /// <summary>A predictor of 24 bit samples with weights large enough that the sum needs 64 bits.</summary>
    LargeWeights = 2,
}
