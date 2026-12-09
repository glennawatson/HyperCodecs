// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a fault a test puts into a Zstandard frame.</summary>
public enum FrameDamage
{
    /// <summary>The reserved descriptor bit is set.</summary>
    ReservedFlag = 0,

    /// <summary>A block uses the undefined block type.</summary>
    ReservedBlockType = 1,

    /// <summary>A block is larger than the window the frame declares.</summary>
    BlockLargerThanWindow = 2,

    /// <summary>The declared content size is not what the blocks hold.</summary>
    ContentSizeMismatch = 3,

    /// <summary>The checksum does not match the content.</summary>
    WrongChecksum = 4,

    /// <summary>The checksum flag is set but the checksum is missing.</summary>
    MissingChecksum = 5,

    /// <summary>The frame ends inside its header.</summary>
    TruncatedHeader = 6,

    /// <summary>The frame ends inside a block.</summary>
    TruncatedBlock = 7,
}
