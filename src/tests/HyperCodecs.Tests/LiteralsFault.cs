// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a fault a test puts into a Zstandard literals section.</summary>
public enum LiteralsFault
{
    /// <summary>The section has no bytes.</summary>
    EmptyBlock = 0,

    /// <summary>The header needs more bytes than the section has.</summary>
    TruncatedHeader = 1,

    /// <summary>The section expands to more bytes than the scratch buffer holds.</summary>
    LargerThanTheScratch = 2,

    /// <summary>The header names more payload bytes than the section has.</summary>
    PayloadShorterThanTheHeader = 3,

    /// <summary>A treeless section comes before any tree.</summary>
    TreelessWithoutATree = 4,

    /// <summary>A four-stream section has no room for the jump table.</summary>
    JumpTableMissing = 5,

    /// <summary>A four-stream section expands to fewer literals than the streams need.</summary>
    JumpTableForTooFewLiterals = 6,

    /// <summary>A stream is longer than the bytes that remain.</summary>
    StreamLongerThanTheBlock = 7,

    /// <summary>A stream holds more bits than the literals use.</summary>
    UnusedBitsInTheStream = 8,
}
