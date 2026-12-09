// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a way a FLAC frame header codes its block size or sample rate in extra bytes.</summary>
public enum ExplicitCoding
{
    /// <summary>The block size follows as 16 bits.</summary>
    BlockSixteenBits = 0,

    /// <summary>The sample rate follows as kilohertz in 8 bits.</summary>
    RateKilohertz = 1,

    /// <summary>The sample rate follows as hertz in 16 bits.</summary>
    RateHertz = 2,

    /// <summary>The sample rate follows as tens of hertz in 16 bits.</summary>
    RateTens = 3,
}
