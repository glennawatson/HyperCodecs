// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Selects how the FFV1 writer codes sample differences.</summary>
public enum Ffv1Coding
{
    /// <summary>Range coding with the default transition table.</summary>
    Range = 0,

    /// <summary>Adaptive Golomb-Rice coding with zero-difference runs.</summary>
    GolombRice = 1,
}
