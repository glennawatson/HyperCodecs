// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Opus;

namespace HyperCodecs.Tests;

/// <summary>Tests that the Opus range decoder reads back what the encoder wrote, for every kind of symbol it handles.</summary>
public sealed class OpusRangeDecoderTests
{
    /// <summary>The seed of the random sequence.</summary>
    private const uint Seed = 8_675_309;

    /// <summary>The first xorshift shift.</summary>
    private const int ShiftA = 13;

    /// <summary>The second xorshift shift.</summary>
    private const int ShiftB = 17;

    /// <summary>The third xorshift shift.</summary>
    private const int ShiftC = 5;

    /// <summary>The symbols coded in each trial.</summary>
    private const int Symbols = 200;

    /// <summary>The trials run.</summary>
    private const int Trials = 50;

    /// <summary>The size of each packet in bytes.</summary>
    private const int PacketBytes = 1_024;

    /// <summary>The kinds of symbol coded.</summary>
    private const int Kinds = 5;

    /// <summary>The frequency total used by the plain symbols.</summary>
    private const uint Total = 37;

    /// <summary>The bits of the total of the table coded symbols.</summary>
    private const int TableBits = 8;

    /// <summary>The symbols in the table.</summary>
    private const uint TableSymbols = 4;

    /// <summary>The most bits a bit with a probability reads.</summary>
    private const uint MaximumLogarithmProbability = 7;

    /// <summary>The most raw bits one symbol reads.</summary>
    private const uint MaximumRawBits = 24;

    /// <summary>The symbols coded to measure the bits used.</summary>
    private const uint CountedSymbols = 100;

    /// <summary>The largest range of a uniform number.</summary>
    private const uint MaximumUniform = 100_000;

    /// <summary>The smallest range of a uniform number.</summary>
    private const uint MinimumUniform = 2;

    /// <summary>The values a bit takes.</summary>
    private const uint BitValues = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The inverse cumulative frequencies of a four symbol alphabet that totals 256.</summary>
    private static readonly byte[] InverseCumulativeDistribution = [200, 100, 40, 0];

    /// <summary>A short packet of arbitrary bytes.</summary>
    private static readonly byte[] SmallPacket = [0x01, 0x02, 0x03, 0x04];

    /// <summary>A packet of two zero bytes.</summary>
    private static readonly byte[] ZeroPacket = [0x00, 0x00];

    /// <summary>The kinds of symbol the test codes.</summary>
    private enum SymbolKind
    {
        /// <summary>A symbol with a frequency out of a total.</summary>
        Plain = 0,

        /// <summary>A bit with a probability that is a power of two.</summary>
        Bit = 1,

        /// <summary>A symbol of a table of inverse cumulative frequencies.</summary>
        Table = 2,

        /// <summary>Raw bits read from the back of the packet.</summary>
        Raw = 3,

        /// <summary>A number that is uniform below a limit.</summary>
        Uniform = 4,
    }

    /// <summary>Every kind of symbol, in a random order, is decoded to the value that was encoded.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_RandomSymbols_ReadsBackWhatWasEncoded()
    {
        var state = Seed;
        for (var trial = 0; trial < Trials; trial++)
        {
            var kinds = new SymbolKind[Symbols];
            var values = new uint[Symbols];
            var limits = new uint[Symbols];
            var encoder = new OpusRangeEncoder(PacketBytes);
            for (var symbolIndex = 0; symbolIndex < Symbols; symbolIndex++)
            {
                kinds[symbolIndex] = (SymbolKind)(Next(ref state) % Kinds);
                (limits[symbolIndex], values[symbolIndex]) = Pick(kinds[symbolIndex], ref state);
                Encode(encoder, kinds[symbolIndex], values[symbolIndex], limits[symbolIndex]);
            }

            var packet = encoder.Finish();

            await Assert.That(Matches(packet, kinds, values, limits)).IsEqualTo(Symbols).Because($"trial {trial}");
        }
    }

    /// <summary>The bits used grow as symbols are read and never pass the packet's size.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Tell_AfterSymbols_CountsWithinThePacket()
    {
        var encoder = new OpusRangeEncoder(PacketBytes);
        for (uint countedSymbolIndex = 0; countedSymbolIndex < CountedSymbols; countedSymbolIndex++)
        {
            encoder.Encode(countedSymbolIndex % Total, (countedSymbolIndex % Total) + 1, Total);
        }

        var packet = encoder.Finish();
        var readings = Measure(packet);

        await Assert.That(readings.After).IsGreaterThan(readings.Before);
        await Assert.That(readings.After).IsLessThanOrEqualTo(packet.Length * ByteBits);
        await Assert.That(readings.Fractional).IsGreaterThanOrEqualTo((readings.After - 1) * ByteBits);
    }

    /// <summary>A uniform number below one is always zero and takes no bits, and damaged data never gives a value above the limit.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReadUnsigned_DamagedData_StaysBelowTheLimit()
    {
        var highest = HighestUniformOfGarbage();

        await Assert.That(highest).IsLessThan(MaximumUniform);
        await Assert.That(ReadSingleValueUniform()).IsEqualTo(0U);
    }

    /// <summary>Raw bits read past both ends of a short packet come out as zeros and do not fail.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReadRaw_PastTheEndOfThePacket_ReadsZeros() => await Assert.That(ReadRawOfAShortPacket()).IsEqualTo(0U);

    /// <summary>Reads many uniform numbers from bytes that were not coded and finds the highest.</summary>
    /// <returns>The highest value.</returns>
    private static uint HighestUniformOfGarbage()
    {
        var state = Seed;
        var garbage = new byte[PacketBytes];
        for (var index = 0; index < garbage.Length; index++)
        {
            garbage[index] = (byte)Next(ref state);
        }

        var decoder = new OpusRangeDecoder(garbage);
        uint highest = 0;
        for (var read = 0; read < Symbols * Kinds; read++)
        {
            highest = Math.Max(highest, decoder.ReadUnsigned(MaximumUniform));
        }

        return highest;
    }

    /// <summary>Reads a uniform number with only one possible value.</summary>
    /// <returns>The value.</returns>
    private static uint ReadSingleValueUniform() => new OpusRangeDecoder(SmallPacket).ReadUnsigned(1);

    /// <summary>Reads more raw bits than a packet of two bytes holds and combines everything read past the bytes.</summary>
    /// <returns>The raw bits read after the packet was used up.</returns>
    private static uint ReadRawOfAShortPacket()
    {
        var decoder = new OpusRangeDecoder(ZeroPacket);
        uint last = 0;
        for (var read = 0; read < Kinds; read++)
        {
            last = decoder.ReadRaw((int)MaximumRawBits);
        }

        return last;
    }

    /// <summary>Reads the counted symbols and notes how many bits the decoder says it used.</summary>
    /// <param name="packet">The packet.</param>
    /// <returns>The readings.</returns>
    private static TellReadings Measure(byte[] packet)
    {
        var decoder = new OpusRangeDecoder(packet);
        var before = decoder.Tell();
        for (var countedSymbolIndex = 0; countedSymbolIndex < CountedSymbols; countedSymbolIndex++)
        {
            var symbol = decoder.Decode(Total);
            decoder.Update(symbol, symbol + 1, Total);
        }

        return new(before, decoder.Tell(), decoder.TellFractional());
    }

    /// <summary>Decodes the packet and counts the symbols that match what was encoded.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="kinds">The kind of each symbol.</param>
    /// <param name="values">The value of each symbol.</param>
    /// <param name="limits">The limit of each symbol.</param>
    /// <returns>The number of symbols that matched.</returns>
    private static int Matches(byte[] packet, SymbolKind[] kinds, uint[] values, uint[] limits)
    {
        var decoder = new OpusRangeDecoder(packet);
        var matched = 0;
        for (var kindIndex = 0; kindIndex < kinds.Length; kindIndex++)
        {
            matched += Read(ref decoder, kinds[kindIndex], limits[kindIndex]) == values[kindIndex] ? 1 : 0;
        }

        return matched;
    }

    /// <summary>Reads one symbol of a kind.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="limit">The kind's limit: the total, the bit count or the range.</param>
    /// <returns>The value.</returns>
    private static uint Read(ref OpusRangeDecoder decoder, SymbolKind kind, uint limit)
    {
        switch (kind)
        {
            case SymbolKind.Plain:
            {
                var symbol = decoder.Decode(Total);
                decoder.Update(symbol, symbol + 1, Total);
                return symbol;
            }

            case SymbolKind.Bit:
            {
                return decoder.ReadBit((int)limit) ? 1U : 0U;
            }

            case SymbolKind.Table:
            {
                return (uint)decoder.ReadSymbol(InverseCumulativeDistribution, TableBits);
            }

            case SymbolKind.Raw:
            {
                return decoder.ReadRaw((int)limit);
            }

            default:
            {
                return decoder.ReadUnsigned(limit);
            }
        }
    }

    /// <summary>Writes one symbol of a kind.</summary>
    /// <param name="encoder">The encoder.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="value">The value.</param>
    /// <param name="limit">The kind's limit.</param>
    private static void Encode(OpusRangeEncoder encoder, SymbolKind kind, uint value, uint limit)
    {
        switch (kind)
        {
            case SymbolKind.Plain:
            {
                encoder.Encode(value, value + 1, Total);
                break;
            }

            case SymbolKind.Bit:
            {
                encoder.EncodeBit(value == 1, (int)limit);
                break;
            }

            case SymbolKind.Table:
            {
                encoder.EncodeSymbol((int)value, InverseCumulativeDistribution, TableBits);
                break;
            }

            case SymbolKind.Raw:
            {
                encoder.EncodeRaw(value, (int)limit);
                break;
            }

            default:
            {
                encoder.EncodeUnsigned(value, limit);
                break;
            }
        }
    }

    /// <summary>Picks a random value and limit for a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="state">The generator state.</param>
    /// <returns>The limit and the value.</returns>
    private static ValueAndLimit Pick(SymbolKind kind, ref uint state)
    {
        switch (kind)
        {
            case SymbolKind.Plain:
            {
                return new(Total, Next(ref state) % Total);
            }

            case SymbolKind.Bit:
            {
                var logarithmProbability = 1 + (Next(ref state) % MaximumLogarithmProbability);
                return new(logarithmProbability, Next(ref state) % BitValues);
            }

            case SymbolKind.Table:
            {
                return new(0, Next(ref state) % TableSymbols);
            }

            case SymbolKind.Raw:
            {
                var bits = 1 + (Next(ref state) % MaximumRawBits);
                return new(bits, Next(ref state) & ((1U << (int)bits) - 1));
            }

            default:
            {
                var total = MinimumUniform + (Next(ref state) % MaximumUniform);
                return new(total, Next(ref state) % total);
            }
        }
    }

    /// <summary>Gets the next number of a small repeatable generator.</summary>
    /// <param name="state">The generator state.</param>
    /// <returns>The number.</returns>
    private static uint Next(ref uint state)
    {
        state ^= state << ShiftA;
        state ^= state >> ShiftB;
        state ^= state << ShiftC;
        return state;
    }

    /// <summary>A random value with the limit it was drawn under.</summary>
    /// <param name="Limit">The limit.</param>
    /// <param name="Value">The value.</param>
    private readonly record struct ValueAndLimit(uint Limit, uint Value);

    /// <summary>What the decoder said about the bits it had used.</summary>
    /// <param name="Before">The bits before any symbol.</param>
    /// <param name="After">The bits after the symbols.</param>
    /// <param name="Fractional">The bits after the symbols, in eighths.</param>
    private readonly record struct TellReadings(int Before, int After, int Fractional);
}
