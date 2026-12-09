// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The ways the fields of an MPEG-2 frame can be wrong.</summary>
public enum FieldFault
{
    /// <summary>Both fields name the same structure.</summary>
    SameStructureTwice = 0,

    /// <summary>The second field has another temporal reference.</summary>
    DifferentTemporalReference = 1,

    /// <summary>One field is bidirectional and the other is not.</summary>
    BidirectionalSecondField = 2,

    /// <summary>A third field follows the pair.</summary>
    ThreeFields = 3,

    /// <summary>A frame picture follows the first field.</summary>
    FrameAfterFirstField = 4,

    /// <summary>The second field has headers but no slices.</summary>
    NoSecondFieldSlices = 5,
}
