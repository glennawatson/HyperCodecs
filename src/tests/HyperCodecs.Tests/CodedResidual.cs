// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A FLAC residual to write: how it is coded and the values.</summary>
/// <param name="Method">The method of residual coding, 0 or 1; larger values are reserved.</param>
/// <param name="PartitionOrder">The log2 of the partitions.</param>
/// <param name="Parameters">The Rice parameter of each partition, or the escape marker for a partition stored without coding.</param>
/// <param name="EscapeWidth">The bits of each value of an escaped partition.</param>
/// <param name="BlockSize">The samples in the block, which with the partition order gives the partition sizes.</param>
/// <param name="Values">The residual values, in order.</param>
public sealed record CodedResidual(int Method, int PartitionOrder, int[] Parameters, int EscapeWidth, int BlockSize, int[] Values);
