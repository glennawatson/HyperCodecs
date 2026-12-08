// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks the Annex A integer coder across every magnitude range, the out-of-band code and out-of-range values.</summary>
public sealed class Jbig2ArithmeticIntegerTests
{
    /// <summary>The staging buffer size of the arithmetic encoder.</summary>
    private const int StagingBytes = 512;

    /// <summary>The number of history bits kept under the leading one.</summary>
    private const int HistoryBit = 0x100;

    /// <summary>The mask of the kept history bits.</summary>
    private const int HistoryMask = HistoryBit - 1;

    /// <summary>The number of prefix ones that select the widest magnitude range.</summary>
    private const int WidestRange = 5;

    /// <summary>The number of magnitude bits in the widest range.</summary>
    private const int WidestBits = 32;

    /// <summary>Integers with an out-of-band code between them.</summary>
    private static readonly int?[] OutOfBandSequence = [int.MaxValue, null, int.MinValue];

    /// <summary>Round-trips values at the edges of every range, after and before each other in one stream.</summary>
    /// <param name="value">The value.</param>
    /// <returns>A task that completes after the values are compared.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(-1)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(-4)]
    [Arguments(19)]
    [Arguments(20)]
    [Arguments(-20)]
    [Arguments(83)]
    [Arguments(84)]
    [Arguments(339)]
    [Arguments(340)]
    [Arguments(-340)]
    [Arguments(4435)]
    [Arguments(4436)]
    [Arguments(-4436)]
    [Arguments(1_000_000)]
    [Arguments(int.MaxValue)]
    [Arguments(int.MinValue + 1)]
    [Arguments(int.MinValue)]
    public async Task ReadWrite_RangeEdge_RoundTrips(int value) => await Assert.That(RoundTrip([value, value, 0, value])).IsEquivalentTo(new int?[] { value, value, 0, value });

    /// <summary>Round-trips the out-of-band code between integers.</summary>
    /// <returns>A task that completes after the values are compared.</returns>
    [Test]
    public async Task ReadWrite_OutOfBand_RoundTrips() => await Assert.That(RoundTrip(OutOfBandSequence)).IsEquivalentTo(OutOfBandSequence);

    /// <summary>Rejects an out-of-band code where an integer is required.</summary>
    /// <returns>A task that completes after the code is rejected.</returns>
    [Test]
    public async Task ReadRequired_OutOfBand_ThrowsInvalidData() => await Assert.That(static () => ReadRequired(null)).Throws<InvalidDataException>();

    /// <summary>Reads a required integer that is present.</summary>
    /// <returns>A task that completes after the value is compared.</returns>
    [Test]
    public async Task ReadRequired_Integer_ReturnsValue() => await Assert.That(ReadRequired(int.MinValue)).IsEqualTo(int.MinValue);

    /// <summary>Rejects magnitudes in the widest range that leave the signed range.</summary>
    /// <param name="negative">Whether the value is negative.</param>
    /// <returns>A task that completes after the value is rejected.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Read_MagnitudeBeyondSignedRange_ThrowsInvalidData(bool negative) =>
        await Assert.That(() => ReadRaw(negative)).Throws<InvalidDataException>();

    /// <summary>Writes and reads each value in the same integer context.</summary>
    /// <param name="values">The values, where null is out of band.</param>
    /// <returns>The values read back.</returns>
    private static int?[] RoundTrip(int?[] values)
    {
        var payload = new FaxPayloadStorage(StagingBytes);
        try
        {
            Span<byte> staging = stackalloc byte[StagingBytes];
            var states = new byte[ArithmeticIntegers.StateCount];
            var encoder = new ArithmeticEncoder(ref payload, staging);
            foreach (var value in values)
            {
                ArithmeticIntegers.Write(ref encoder, states, IntegerContext.Width, value);
            }

            encoder.Finish();
            var decoder = new ArithmeticDecoder(payload.WrittenSpan);
            var readStates = new byte[ArithmeticIntegers.StateCount];
            var result = new int?[values.Length];
            for (var index = 0; index < result.Length; index++)
            {
                result[index] = ArithmeticIntegers.Read(ref decoder, readStates, IntegerContext.Width);
            }

            return result;
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Writes one value and reads it as a required integer.</summary>
    /// <param name="value">The value, where null is out of band.</param>
    /// <returns>The value read back.</returns>
    private static int ReadRequired(int? value)
    {
        var payload = new FaxPayloadStorage(StagingBytes);
        try
        {
            Span<byte> staging = stackalloc byte[StagingBytes];
            var encoder = new ArithmeticEncoder(ref payload, staging);
            ArithmeticIntegers.Write(ref encoder, new byte[ArithmeticIntegers.StateCount], IntegerContext.Height, value);
            encoder.Finish();
            var decoder = new ArithmeticDecoder(payload.WrittenSpan);
            return ArithmeticIntegers.ReadRequired(ref decoder, new byte[ArithmeticIntegers.StateCount], IntegerContext.Height);
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Codes the widest range with every magnitude bit set and reads it back.</summary>
    /// <param name="negative">Whether the sign bit is set.</param>
    /// <returns>The decoded value, which the reader rejects.</returns>
    private static int? ReadRaw(bool negative)
    {
        var payload = new FaxPayloadStorage(StagingBytes);
        try
        {
            Span<byte> staging = stackalloc byte[StagingBytes];
            var encoder = new ArithmeticEncoder(ref payload, staging);
            var states = new byte[ArithmeticIntegers.StateCount];
            var history = 1;
            WriteBit(ref encoder, states, ref history, negative ? 1 : 0);
            for (var index = 0; index < WidestRange; index++)
            {
                WriteBit(ref encoder, states, ref history, 1);
            }

            for (var index = 0; index < WidestBits; index++)
            {
                WriteBit(ref encoder, states, ref history, 1);
            }

            encoder.Finish();
            var decoder = new ArithmeticDecoder(payload.WrittenSpan);
            return ArithmeticIntegers.Read(ref decoder, new byte[ArithmeticIntegers.StateCount], IntegerContext.Width);
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Writes one decision with the integer coder's history rule, using the context block of the width coder.</summary>
    /// <param name="encoder">The arithmetic stream.</param>
    /// <param name="states">The state table.</param>
    /// <param name="history">The accumulated history and leading one.</param>
    /// <param name="bit">The decision.</param>
    private static void WriteBit(scoped ref ArithmeticEncoder encoder, byte[] states, ref int history, int bit)
    {
        const int ContextCount = 0x200;
        encoder.WriteBit(ref states[(((int)IntegerContext.Width) * ContextCount) + history], bit);
        var next = (history << 1) | bit;
        history = history < HistoryBit ? next : (next & HistoryMask) | HistoryBit;
    }
}
