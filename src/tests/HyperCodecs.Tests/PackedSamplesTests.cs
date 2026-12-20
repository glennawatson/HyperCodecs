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

    /// <summary>The lower and upper bounds per keyed component.</summary>
    private const int KeyBounds = 2;

    /// <summary>Checks that two distinct 16-bit values that round to the same byte can have different opacity.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Unpack_ColorKey_UsesTheRawWideSamples()
    {
        var tables = CreateTables(1);
        byte[] samples = [0, 0];
        byte[] alpha = [255, 255];
        PackedSamples.Unpack([0x01, 0x00, 0x01, 0x01], WideBits, tables, [0x0100, 0x0100], samples, alpha);
        await Assert.That(samples[0]).IsEqualTo(samples[1]);
        await Assert.That(Convert.ToHexString(alpha)).IsEqualTo("00FF");
    }

    /// <summary>Checks that all components must match and the last packed pixel ignores padding bits.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Unpack_ColorKey_RequiresEveryComponentToMatch()
    {
        const int Pixels = 3;
        var tables = CreateTables(KeyBounds);
        var samples = new byte[Pixels * KeyBounds];
        var alpha = new byte[Pixels];
        PackedSamples.Unpack([0x1B, 0x2F], TwoBits, tables, [0, 0, 1, TwoBits], samples, alpha);
        await Assert.That(Convert.ToHexString(alpha)).IsEqualTo("00FF00");
        await Assert.That(samples[^1]).IsEqualTo(tables[TableSize + TwoBits]);
    }

    /// <summary>Checks that a short alpha span or aliased outputs are refused before any output changes.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Unpack_ColorKey_RejectsWrongAlphaSizeAndOverlappingOutputs()
    {
        var tables = CreateTables(1);
        byte[] samples = [0xA6];
        await Assert.That(() => PackedSamples.Unpack([1], ByteBits, tables, [0, 1], samples, [])).Throws<ArgumentException>();
        await Assert.That(() => PackedSamples.Unpack([1], ByteBits, tables, [0, 1], samples, samples)).Throws<ArgumentException>();
        await Assert.That(Convert.ToHexString(samples)).IsEqualTo("A6");
    }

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
                    var tables = CreateTables(Components);
                    var samples = new byte[row.Count];
                    PackedSamples.Unpack(row.Packed, row.Bits, tables, samples);
                    for (var index = 0; index < row.Count; index++)
                    {
                        if (samples[index] != tables[((index % Components) * TableSize) + Reference(row.Packed, row.Bits, index)])
                        {
                            return false;
                        }
                    }

                    return CheckColorKey(row, tables, samples);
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
        await Assert.That(static () => PackedSamples.Unpack([1], ByteBits, new byte[TableSize], [0], new byte[1], new byte[1])).Throws<ArgumentException>();
        await Assert.That(static () => PackedSamples.Unpack(new byte[1], ByteBits, new byte[TableSize * Components], new byte[1])).Throws<ArgumentException>();
    }

    /// <summary>Builds distinct component lookup tables for the generated checks.</summary>
    /// <param name="components">The number of tables.</param>
    /// <returns>The concatenated tables.</returns>
    private static byte[] CreateTables(int components)
    {
        var tables = new byte[components * TableSize];
        for (var index = 0; index < tables.Length; index++)
        {
            tables[index] = (byte)((index * TableStep) + (index / TableSize));
        }

        return tables;
    }

    /// <summary>Uses the first pixel as an exact colour key and compares with raw, bit-by-bit reference samples.</summary>
    /// <param name="row">The generated row.</param>
    /// <param name="tables">The component lookup tables.</param>
    /// <param name="mapped">The expected mapped sample bytes.</param>
    /// <returns>Whether the samples and alpha match the reference.</returns>
    private static bool CheckColorKey(PackedSampleRow row, byte[] tables, byte[] mapped)
    {
        var key = new int[Components * KeyBounds];
        for (var component = 0; component < Components; component++)
        {
            var value = RawReference(row.Packed, row.Bits, component);
            key[component * KeyBounds] = value;
            key[(component * KeyBounds) + 1] = value;
        }

        var samples = new byte[row.Count];
        var alpha = new byte[row.Count / Components];
        PackedSamples.Unpack(row.Packed, row.Bits, tables, key, samples, alpha);
        for (var pixel = 0; pixel < alpha.Length; pixel++)
        {
            if (alpha[pixel] != ExpectedAlpha(row, key, pixel))
            {
                return false;
            }
        }

        return samples.AsSpan().SequenceEqual(mapped);
    }

    /// <summary>Checks whether any component of a pixel differs from the key.</summary>
    /// <param name="row">The generated row.</param>
    /// <param name="key">The exact values used for the colour key.</param>
    /// <param name="pixel">The pixel being checked.</param>
    /// <returns>255 if any component differs, otherwise 0.</returns>
    private static byte ExpectedAlpha(PackedSampleRow row, int[] key, int pixel)
    {
        for (var component = 0; component < Components; component++)
        {
            if (RawReference(row.Packed, row.Bits, (pixel * Components) + component) != key[component * KeyBounds])
            {
                return byte.MaxValue;
            }
        }

        return 0;
    }

    /// <summary>Reads one sample bit by bit, rounding 16-bit samples to 8 bits.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bits">The bits per sample.</param>
    /// <param name="index">The sample.</param>
    /// <returns>The sample value.</returns>
    private static int Reference(byte[] packed, int bits, int index)
    {
        var value = RawReference(packed, bits, index);
        return bits == WideBits ? (int)Math.Round(value * (double)byte.MaxValue / ushort.MaxValue, MidpointRounding.AwayFromZero) : value;
    }

    /// <summary>Reads one raw sample bit by bit.</summary>
    /// <param name="packed">The packed row.</param>
    /// <param name="bits">The sample depth.</param>
    /// <param name="index">The sample index.</param>
    /// <returns>The raw sample value.</returns>
    private static int RawReference(byte[] packed, int bits, int index)
    {
        var value = 0;
        for (var bit = index * bits; bit < (index + 1) * bits; bit++)
        {
            value = (value << 1) | ((packed[bit / ByteBits] >> (ByteBits - 1 - (bit % ByteBits))) & 1);
        }

        return value;
    }
}
