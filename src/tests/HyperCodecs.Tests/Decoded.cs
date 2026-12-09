// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>What happened when a damaged picture was decoded.</summary>
public enum Decoded
{
    /// <summary>A picture came out.</summary>
    Frame = 0,

    /// <summary>The decoder refused the picture as damaged.</summary>
    Refused = 1,

    /// <summary>The decoder refused the picture as a kind it does not decode.</summary>
    Unsupported = 2,

    /// <summary>Something else happened.</summary>
    Other = 3,
}
