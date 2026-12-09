// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a fault a test puts into a Zstandard probability description.</summary>
public enum DescriptionFault
{
    /// <summary>The probabilities add up to less than the table size.</summary>
    TooLittleProbability = 0,

    /// <summary>Only one symbol is present.</summary>
    OneSymbol = 1,

    /// <summary>The bytes end before the description does.</summary>
    Truncated = 2,

    /// <summary>A run of omitted symbols is longer than the alphabet.</summary>
    ZeroRunPastTheAlphabet = 3,
}
