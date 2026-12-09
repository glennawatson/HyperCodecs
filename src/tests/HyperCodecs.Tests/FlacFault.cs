// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a fault a test puts into a FLAC frame that the decoder must refuse.</summary>
public enum FlacFault
{
    /// <summary>The padding bit before a subframe is set.</summary>
    SubframePadding = 0,

    /// <summary>The subframe type is one the format reserves.</summary>
    ReservedSubframeType = 1,

    /// <summary>The wasted bits are as many as the bits of the sample.</summary>
    AllBitsWasted = 2,

    /// <summary>A fixed predictor has a larger order than the block has samples.</summary>
    OrderLargerThanBlock = 3,

    /// <summary>The precision of linear coefficients is the value the format forbids.</summary>
    ForbiddenPrecision = 4,

    /// <summary>The shift of a linear predictor is negative.</summary>
    NegativeShift = 5,

    /// <summary>The method of residual coding is reserved.</summary>
    ReservedResidualMethod = 6,

    /// <summary>The first partition is smaller than the predictor order.</summary>
    PartitionSmallerThanOrder = 7,

    /// <summary>The block size is not a multiple of the number of partitions.</summary>
    PartitionsDoNotDivideTheBlock = 8,

    /// <summary>The frame ends before its residual does.</summary>
    ResidualCutShort = 9,

    /// <summary>A Rice code is so long that its value does not fit.</summary>
    RiceCodeTooLong = 10,

    /// <summary>The header check is wrong.</summary>
    BadHeader = 11,

    /// <summary>The frame has fewer bytes than the header and the check.</summary>
    FrameTooShort = 12,

    /// <summary>The frame has a different number of channels from the stream.</summary>
    WrongChannelCount = 13,

    /// <summary>The block holds a verbatim subframe that is cut short.</summary>
    VerbatimCutShort = 14,

    /// <summary>A fixed predictor of order four is used in a block of two samples.</summary>
    FixedOrderLargerThanBlock = 15,

    /// <summary>A linear predictor of order 32 is used in a block of 16 samples.</summary>
    LinearOrderLargerThanBlock = 16,

    /// <summary>A Rice coded value is larger than 32 bits.</summary>
    RiceValueTooLarge = 17,
}
