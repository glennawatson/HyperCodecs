// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that bit reversal of packed fax bytes agrees with a bit-by-bit reference at every length.</summary>
public sealed class FaxByteOrderTests
{
    /// <summary>The longest span checked, longer than several vectors so partial tails are included.</summary>
    private const int MaximumLength = 80;

    /// <summary>The seed of the repeatable bytes.</summary>
    private const int Seed = 0x0FA8;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The mask that flips every sample.</summary>
    private const byte Invert = 0xFF;

    /// <summary>Checks the vector path and the scalar tail for each length, with and without inversion.</summary>
    /// <param name="polarity">The exclusive or mask applied after reversing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments(Invert)]
    public async Task Reverse_EveryLength_MatchesBitByBitReference(byte polarity)
    {
        var random = new SeededRandom(Seed);
        for (var length = 0; length <= MaximumLength; length++)
        {
            var source = new byte[length];
            random.NextBytes(source);
            var destination = new byte[length];
            FaxByteOrder.Reverse(source, destination, polarity);
            for (var index = 0; index < length; index++)
            {
                await Assert.That(destination[index]).IsEqualTo((byte)(ReferenceReverse(source[index]) ^ polarity));
            }
        }
    }

    /// <summary>Checks the in-place overload and the packed word overload against the byte overload.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reverse_InPlaceAndWord_MatchesByteReversal()
    {
        const int Length = 37;
        var bytes = new byte[Length];
        new SeededRandom(Seed).NextBytes(bytes);
        var expected = bytes.Select(ReferenceReverse).ToArray();
        var word = BitConverter.ToUInt32(bytes, 0);
        var reversedWord = FaxByteOrder.Reverse(word);
        FaxByteOrder.Reverse(bytes.AsSpan());
        await Assert.That(bytes).IsEquivalentTo(expected);
        await Assert.That(BitConverter.GetBytes(reversedWord)).IsEquivalentTo(expected.AsSpan(0, sizeof(uint)).ToArray());
    }

    /// <summary>Reverses one byte one bit at a time.</summary>
    /// <param name="value">The byte to reverse.</param>
    /// <returns>The reversed byte.</returns>
    private static byte ReferenceReverse(byte value)
    {
        var result = 0;
        for (var bit = 0; bit < ByteBits; bit++)
        {
            result |= ((value >> bit) & 1) << (ByteBits - 1 - bit);
        }

        return (byte)result;
    }
}
