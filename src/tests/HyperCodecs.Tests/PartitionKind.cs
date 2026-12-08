// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a way a test partitions a FLAC residual.</summary>
public enum PartitionKind
{
    /// <summary>Four partitions, each Rice coded.</summary>
    FourRice = 0,

    /// <summary>Two partitions, the first stored without coding.</summary>
    EscapedPartition = 1,

    /// <summary>Two partitions, the first stored without coding and with no bits for each value.</summary>
    EscapedZeroBits = 2,

    /// <summary>Two Rice partitions with the longer parameters of the second method.</summary>
    SecondMethod = 3,
}
