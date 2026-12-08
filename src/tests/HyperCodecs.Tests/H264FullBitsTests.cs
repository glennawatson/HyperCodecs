// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks the bit reader of the full H.264 engine on the edges of its input.</summary>
public sealed class H264FullBitsTests
{
    /// <summary>The number of bytes that hold a run of zero bits as long as an Exp-Golomb prefix can be.</summary>
    private const int LongZeroRunBytes = 5;

    /// <summary>The number of bytes of the small data the reads are checked on.</summary>
    private const int DataBytes = 2;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits one past what a read can return.</summary>
    private const int TooManyBits = 33;

    /// <summary>Checks that a prefix of zeros that is as long as a code can be is refused, even when the data goes on.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadUnsignedExponentialGolomb_ALongRunOfZeros_IsRefused()
    {
        var bits = new H264FullBits();
        bits.Start(new byte[LongZeroRunBytes + 1], LongZeroRunBytes + 1, 0);

        await Assert.That(() => bits.ReadUnsignedExponentialGolomb()).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a prefix of zeros that runs past the end of the data is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadUnsignedExponentialGolomb_ZerosToTheEndOfTheData_AreRefused()
    {
        var bits = new H264FullBits();
        bits.Start([0], 1, 0);

        await Assert.That(() => bits.ReadUnsignedExponentialGolomb()).Throws<InvalidDataException>();
        await Assert.That(bits.IsOverrun).IsTrue();
    }

    /// <summary>Checks that a read of more bits than a value holds is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadBits_MoreThanThirtyTwo_IsRefused()
    {
        var bits = new H264FullBits();
        bits.Start(new byte[LongZeroRunBytes], LongZeroRunBytes, 0);

        await Assert.That(() => bits.ReadBits(TooManyBits)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks the small codes, the alignment and the end of the data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reads_SmallCodesAndAlignsToBytes()
    {
        var bits = new H264FullBits();
        bits.Start([0xA6, 0x80], DataBytes, 0);

        await Assert.That(bits.ReadTruncatedExponentialGolomb(1)).IsEqualTo(0);
        await Assert.That(bits.ReadSignedExponentialGolomb()).IsEqualTo(1);
        await Assert.That(bits.MoreData()).IsTrue();
        bits.Align();
        await Assert.That(bits.Position).IsEqualTo(ByteBits);
        await Assert.That(bits.ByteLength).IsEqualTo(DataBytes);
        await Assert.That(bits.MoreData()).IsFalse();
    }
}
