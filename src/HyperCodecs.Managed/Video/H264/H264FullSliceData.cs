// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The bytes that carry the slice data of a slice and where the data starts.</summary>
internal sealed class H264FullSliceData
{
    /// <summary>Gets the payload of the NAL unit, without emulation prevention bytes.</summary>
    internal byte[] RawByteSequencePayload { get; private set; } = [];

    /// <summary>Gets or sets the number of bytes of the payload.</summary>
    internal int Length { get; set; }

    /// <summary>Gets or sets the bit where the slice data starts.</summary>
    internal long DataBit { get; set; }

    /// <summary>Gets or sets the reader of partition B, which carries the residual of intra macroblocks.
    /// It is <see langword="null"/> when the slice data is not partitioned or the partition is missing.</summary>
    internal H264FullBits? PartitionB { get; set; }

    /// <summary>Gets or sets the reader of partition C, which carries the residual of inter macroblocks.
    /// It is <see langword="null"/> when the slice data is not partitioned or the partition is missing.</summary>
    internal H264FullBits? PartitionC { get; set; }

    /// <summary>Gets or sets a value indicating whether the slice data is split into partitions.</summary>
    internal bool IsPartitioned { get; set; }

    /// <summary>Points the slice data at the payload of a NAL unit.</summary>
    /// <param name="rawByteSequencePayload">The payload, without emulation prevention bytes.</param>
    /// <param name="length">The number of bytes of the payload.</param>
    /// <param name="dataBit">The bit where the slice data starts.</param>
    internal void SetPayload(byte[] rawByteSequencePayload, int length, long dataBit)
    {
        RawByteSequencePayload = rawByteSequencePayload;
        Length = length;
        DataBit = dataBit;
    }
}
