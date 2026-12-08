// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The fields that an FFV1 configuration record can hold invalid values for.</summary>
public enum Ffv1InvalidField
{
    /// <summary>More slice columns than the picture has columns.</summary>
    Columns = 0,

    /// <summary>More slice rows than the picture has rows.</summary>
    Rows = 1,

    /// <summary>No quantization sets.</summary>
    NoSets = 2,

    /// <summary>More quantization sets than the format allows.</summary>
    TooManySets = 3,

    /// <summary>Tables that give more contexts than the format allows.</summary>
    TooManyContexts = 4,

    /// <summary>A run longer than the table.</summary>
    LongRun = 5,

    /// <summary>A slice checksum flag above 1.</summary>
    Parity = 6,

    /// <summary>An intra flag above 1.</summary>
    Intra = 7,

    /// <summary>A probability transition outside a byte.</summary>
    Transition = 8,

    /// <summary>An initial state that is zero.</summary>
    InitialState = 9,
}
