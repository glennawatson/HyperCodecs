// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the termination rules of the forward high throughput bit reader.</summary>
public sealed class Jpeg2000HighThroughputForwardBitsTests
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Reads zero bits past the end of a signalling stream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PastEndOfSignallingStream_ReturnsZero() =>
        await Assert.That(ReadSignalling()).IsEqualTo(0U);

    /// <summary>Rejects reading more than one appended byte past a magnitude stream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PastEndOfMagnitudeStream_Throws() =>
        await Assert.That(ReadMagnitudePastEnd).Throws<InvalidDataException>();

    /// <summary>Rejects a stuffed byte that has its high bit set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_InvalidStuffingBit_Throws() =>
        await Assert.That(ReadInvalidStuffing).Throws<InvalidDataException>();

    /// <summary>Reads a byte from an empty signalling stream.</summary>
    /// <returns>The value read.</returns>
    private static uint ReadSignalling()
    {
        var bits = new Jpeg2000HighThroughputForwardBits([], false);
        return bits.Read(ByteBits);
    }

    /// <summary>Reads the synthetic byte and then one more bit.</summary>
    private static void ReadMagnitudePastEnd()
    {
        var bits = new Jpeg2000HighThroughputForwardBits([], true);
        _ = bits.Read(ByteBits);
        _ = bits.Read(ByteBits);
    }

    /// <summary>Reads a byte following 0xFF that sets its stuffed bit.</summary>
    private static void ReadInvalidStuffing()
    {
        var bits = new Jpeg2000HighThroughputForwardBits([0xFF, 0x80], false);
        _ = bits.Read(ByteBits);
        _ = bits.Read(ByteBits);
    }
}
