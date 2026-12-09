// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>How a hand-built test packet lays out a coefficient escape.</summary>
public enum SorensonSparkEscape
{
    /// <summary>The H.263 escape with an 8-bit level, used by Sorenson Spark version 0.</summary>
    Standard = 0,

    /// <summary>The Sorenson Spark version 1 escape with a 7-bit level.</summary>
    Short = 1,

    /// <summary>The Sorenson Spark version 1 escape with an 11-bit level.</summary>
    Long = 2,
}
