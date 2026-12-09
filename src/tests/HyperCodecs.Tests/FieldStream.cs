// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The shapes of the small field streams that the container tests build.</summary>
public enum FieldStream
{
    /// <summary>A top field and a bottom field.</summary>
    Pair = 0,

    /// <summary>Two pairs of fields.</summary>
    TwoPairs = 1,

    /// <summary>A top field and nothing else.</summary>
    LoneField = 2,

    /// <summary>Two top fields.</summary>
    SameFieldTwice = 3,

    /// <summary>A top field followed by a frame picture.</summary>
    FieldThenFrame = 4,

    /// <summary>A top field, then a new sequence header, then a bottom field.</summary>
    FieldThenSequence = 5,
}
