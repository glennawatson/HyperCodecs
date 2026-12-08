// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks that the VP8 coefficient partition table is validated against the packet it describes.</summary>
public sealed class Vp8TokenPartitionsTests
{
    /// <summary>The number of partitions the damaged tables declare.</summary>
    private const int Count = 4;

    /// <summary>The rows the partitions serve.</summary>
    private const int Rows = 4;

    /// <summary>Checks that a table that does not fit in the packet is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_TableLongerThanPacket_ThrowsInvalidData()
    {
        var data = new byte[Count];
        await Assert.That(() => Open(data)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a partition longer than the rest of the packet is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_PartitionLongerThanPacket_ThrowsInvalidData()
    {
        var data = Convert.FromHexString("FF0000" + "000000" + "000000" + "0000");
        await Assert.That(() => Open(data)).Throws<InvalidDataException>();
    }

    /// <summary>Opens the partitions and reads nothing.</summary>
    /// <param name="data">The table and partition bytes.</param>
    /// <returns>Always true.</returns>
    private static bool Open(byte[] data)
    {
        _ = Vp8TokenPartitions.Open(data, Count, Rows);
        return true;
    }
}
