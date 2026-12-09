// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a fault a test puts into an Opus packet.</summary>
public enum PacketDamage
{
    /// <summary>A packet of two frames of different sizes has no length byte.</summary>
    NoLengthForTwoFrames = 0,

    /// <summary>A first length byte says a second follows, and there is none.</summary>
    LengthMissingItsSecondByte = 1,

    /// <summary>A packet of the arbitrary count kind has no count header.</summary>
    NoCountHeader = 2,

    /// <summary>The count header says padding follows, and its length is missing.</summary>
    PaddingLengthMissing = 3,

    /// <summary>The padding is longer than the packet.</summary>
    PaddingLongerThanThePacket = 4,

    /// <summary>Frames with coded lengths have none.</summary>
    NoLengthForVariableFrames = 5,

    /// <summary>The coded lengths are longer than the packet.</summary>
    LengthsLongerThanThePacket = 6,

    /// <summary>A frame is longer than the format allows.</summary>
    FrameLongerThanTheLimit = 7,

    /// <summary>The frames hold more sound than the format allows a packet.</summary>
    TooManySamples = 8,
}
