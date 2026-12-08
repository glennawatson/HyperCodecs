// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks the backward bit reader on its stop bit, its reads and its refusals.</summary>
public sealed class ZstandardReverseBitsTests
{
    /// <summary>The width of the first value.</summary>
    private const int FirstWidth = 4;

    /// <summary>The width of the second value.</summary>
    private const int SecondWidth = 9;

    /// <summary>The width of the third value.</summary>
    private const int ThirdWidth = 22;

    /// <summary>The width of the last value.</summary>
    private const int LastWidth = 3;

    /// <summary>The first value.</summary>
    private const uint First = 0b1011;

    /// <summary>The second value.</summary>
    private const uint Second = 0x1FF;

    /// <summary>The third value.</summary>
    private const uint Third = 0x3F_FFFF;

    /// <summary>A width wider than any stream these checks make.</summary>
    private const int WideCode = 100;

    /// <summary>Reads back the values a writer put in, in the same order.</summary>
    /// <returns>A task that completes after checking the values.</returns>
    [Test]
    public async Task Read_WrittenValues_ReturnsThemInOrder()
    {
        var stream = new ZstandardReverseBitWriter().Bits(First, FirstWidth).Bits(Second, SecondWidth).Bits(Third, ThirdWidth).Bits(0, LastWidth).ToArray();

        var values = ReadAll(stream);

        await Assert.That(values[0]).IsEqualTo(First);
        await Assert.That(values[1]).IsEqualTo(Second);
        await Assert.That(values[2]).IsEqualTo(Third);
        await Assert.That(values[3]).IsEqualTo(0U);
    }

    /// <summary>Rejects a stream with no stop bit.</summary>
    /// <param name="stream">The stream bytes.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(new byte[0])]
    [Arguments(new byte[] { 0x01, 0x00 })]
    public async Task Constructor_NoStopBit_ThrowsInvalidData(byte[] stream) =>
        await Assert.That(() => Create(stream)).Throws<InvalidDataException>();

    /// <summary>Rejects a read of more bits than remain.</summary>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Read_PastTheStart_ThrowsInvalidData() =>
        await Assert.That(static () => ReadBeyond()).Throws<InvalidDataException>();

    /// <summary>Rejects a Huffman code of no bits or of more bits than are loaded.</summary>
    /// <param name="count">The code width.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(WideCode)]
    public async Task SkipCode_InvalidWidth_ThrowsInvalidData(int count) =>
        await Assert.That(() => Skip(count)).Throws<InvalidDataException>();

    /// <summary>Reads four values from a stream.</summary>
    /// <param name="stream">The stream.</param>
    /// <returns>The values.</returns>
    private static uint[] ReadAll(byte[] stream)
    {
        var bits = new ZstandardReverseBits(stream);
        return [bits.Read(FirstWidth), bits.Read(SecondWidth), bits.Read(ThirdWidth), bits.Read(LastWidth)];
    }

    /// <summary>Creates a reader and discards it.</summary>
    /// <param name="stream">The stream.</param>
    private static void Create(byte[] stream) => _ = new ZstandardReverseBits(stream).RemainingBits;

    /// <summary>Reads more bits than a small stream holds.</summary>
    private static void ReadBeyond()
    {
        var bits = new ZstandardReverseBits(new ZstandardReverseBitWriter().Bits(1, LastWidth).ToArray());
        _ = bits.Read(FirstWidth);
    }

    /// <summary>Skips a code width on a small stream.</summary>
    /// <param name="count">The width.</param>
    private static void Skip(int count)
    {
        var bits = new ZstandardReverseBits(new ZstandardReverseBitWriter().Bits(1, LastWidth).ToArray());
        bits.SkipCode(count);
    }
}
