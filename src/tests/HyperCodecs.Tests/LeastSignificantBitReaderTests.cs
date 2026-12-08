// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Tests;

/// <summary>Checks the bit reader that takes the lowest bit of each byte first.</summary>
public sealed class LeastSignificantBitReaderTests
{
    /// <summary>The bytes in the data of the tests.</summary>
    private const int Length = 24;

    /// <summary>The bits the reader skips before it must load more bytes.</summary>
    private const int SkipBits = 32;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits that need two reads.</summary>
    private const int LongBits = 48;

    /// <summary>The bits of the first read of a long number.</summary>
    private const int LongFirst = 32;

    /// <summary>Checks that skipping more bits than the window holds loads more of the data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Skip_MoreThanTheWindowHolds_LoadsMoreData()
    {
        var data = Data();
        var reader = new LeastSignificantBitReader(data);
        reader.Skip(SkipBits);
        reader.Skip(SkipBits);
        reader.Skip(SkipBits);
        await Assert.That(reader.Read(ByteBits)).IsEqualTo((uint)data[(SkipBits + SkipBits + SkipBits) / ByteBits]);
    }

    /// <summary>Checks that a read of more than 32 bits joins two reads, the first one being the low bits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadLong_MoreThanThirtyTwoBits_JoinsTheTwoReads()
    {
        var data = Data();
        var reader = new LeastSignificantBitReader(data);
        var expected = 0UL;
        for (var index = 0; index < LongBits / ByteBits; index++)
        {
            expected |= (ulong)data[index] << (index * ByteBits);
        }

        await Assert.That(reader.ReadLong(LongBits)).IsEqualTo(expected);
        await Assert.That(new LeastSignificantBitReader(data).ReadLong(LongFirst)).IsEqualTo(BitConverter.ToUInt32(data));
    }

    /// <summary>Makes bytes whose values differ.</summary>
    /// <returns>The bytes.</returns>
    private static byte[] Data() => [.. Enumerable.Range(1, Length).Select(static index => (byte)(index * index))];
}
