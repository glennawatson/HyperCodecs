// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks sample unpacking at every depth against a bit-by-bit reference.</summary>
public sealed class PackedSamplesTests
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits of a wide sample.</summary>
    private const int WideBits = 16;

    /// <summary>The most generated samples.</summary>
    private const int MostSamples = 100;

    /// <summary>The entries in one component's table.</summary>
    private const int TableSize = 256;

    /// <summary>The components per generated pixel.</summary>
    private const int Components = 3;

    /// <summary>The step between entries in the generated tables, so each table maps values to different bytes.</summary>
    private const int TableStep = 7;

    /// <summary>Two bits per sample.</summary>
    private const int TwoBits = 2;

    /// <summary>Four bits per sample.</summary>
    private const int FourBits = 4;

    /// <summary>Checks a known 2-bit row and a known 16-bit row.</summary>
    /// <param name="hex">The packed row in hexadecimal.</param>
    /// <param name="bits">The bits per sample.</param>
    /// <param name="count">The samples.</param>
    /// <param name="expected">The unpacked samples in hexadecimal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("1B", 2, 4, "00010203")]
    [Arguments("A0", 1, 3, "010001")]
    [Arguments("F3", 4, 2, "0F03")]
    [Arguments("FFFF00008080", 16, 3, "FF0080")]
    public async Task Unpack_KnownRows_GiveTheSamples(string hex, int bits, int count, string expected)
    {
        var samples = new byte[count];
        PackedSamples.Unpack(Convert.FromHexString(hex), bits, samples);
        await Assert.That(Convert.ToHexString(samples)).IsEqualTo(expected);
    }

    /// <summary>Checks every depth, odd sample counts and per-component tables against a bit-by-bit reference.</summary>
    [Test]
    public void Unpack_GeneratedRows_MatchTheReference() =>
        Gen.OneOf(1, TwoBits, FourBits, ByteBits, WideBits)
            .SelectMany(static bits => Gen.Int[1, MostSamples].SelectMany(count => Gen.Byte.Array[PackedSamples.GetPackedLength(count * Components, bits)]
                .Select(packed => new PackedSampleRow(packed, bits, count * Components))))
            .Sample(
                static row =>
                {
                    var tables = new byte[Components * TableSize];
                    for (var index = 0; index < tables.Length; index++)
                    {
                        tables[index] = (byte)((index * TableStep) + (index / TableSize));
                    }

                    var samples = new byte[row.Count];
                    PackedSamples.Unpack(row.Packed, row.Bits, tables, samples);
                    for (var index = 0; index < row.Count; index++)
                    {
                        if (samples[index] != tables[((index % Components) * TableSize) + Reference(row.Packed, row.Bits, index)])
                        {
                            return false;
                        }
                    }

                    return true;
                },
                seed: "7Jc5Gx2Pv8Nm");

    /// <summary>Checks that unsupported depths and short rows are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Unpack_BadArguments_Throw()
    {
        await Assert.That(static () => PackedSamples.Unpack(new byte[FourBits], Components, new byte[FourBits])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => PackedSamples.Unpack(new byte[1], ByteBits, new byte[2])).Throws<ArgumentException>();
        await Assert.That(static () => PackedSamples.Unpack(new byte[2], ByteBits, new byte[TableSize + 1], new byte[2])).Throws<ArgumentException>();
    }

    /// <summary>Reads one sample bit by bit, rounding 16-bit samples to 8 bits.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bits">The bits per sample.</param>
    /// <param name="index">The sample.</param>
    /// <returns>The sample value.</returns>
    private static int Reference(byte[] packed, int bits, int index)
    {
        var value = 0;
        for (var bit = index * bits; bit < (index + 1) * bits; bit++)
        {
            value = (value << 1) | ((packed[bit / ByteBits] >> (ByteBits - 1 - (bit % ByteBits))) & 1);
        }

        return bits == WideBits ? (int)Math.Round(value * (double)byte.MaxValue / ushort.MaxValue, MidpointRounding.AwayFromZero) : value;
    }
}
