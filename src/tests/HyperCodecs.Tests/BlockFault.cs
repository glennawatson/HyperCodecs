// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a fault a test puts into a compressed Zstandard block.</summary>
public enum BlockFault
{
    /// <summary>Bytes follow a sequence count of zero.</summary>
    TrailingBytesWithoutSequences = 0,

    /// <summary>The literals are more than the block may produce.</summary>
    LiteralsLargerThanTheOutput = 1,

    /// <summary>The block ends before the sequence count.</summary>
    MissingSequenceCount = 2,

    /// <summary>A two-byte count has only its first byte.</summary>
    TruncatedTwoByteCount = 3,

    /// <summary>A three-byte count is cut short.</summary>
    TruncatedThreeByteCount = 4,

    /// <summary>The count is more than the output can hold.</summary>
    TooManySequences = 5,

    /// <summary>A three-byte count is more than the output can hold.</summary>
    TooManyForAThreeByteCount = 6,

    /// <summary>Bits are left in the stream after the last sequence.</summary>
    UnusedBitsAfterTheLastSequence = 7,
}
