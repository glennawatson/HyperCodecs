// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Checks adaptation of an AV1 multi-symbol palette map.</summary>
public sealed class Av1PaletteMapTests
{
    /// <summary>Rejects a missing tile before reading its arithmetic state.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task CreateReader_NoTilePayload_ThrowsInvalidData() =>
        await Assert.That(static () => { _ = new Av1SymbolReader([], adapt: true); }).Throws<InvalidDataException>();

    /// <summary>Checks that adaptation moves the entries on either side of the observed symbol in opposite directions.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Update_InteriorSymbol_MovesBothBoundaries()
    {
        const byte InitialCount = 15;
        const byte NextCount = 16;
        const ushort FirstBoundary = 0x3C00;
        const ushort SecondBoundary = 0x6200;
        Span<ushort> cumulativeDistributionFunction = [0x4000, 0x6000, 0x8000];
        var count = InitialCount;
        Av1CumulativeDistributionAdaptation.Update(cumulativeDistributionFunction, ref count, 1);

        var first = cumulativeDistributionFunction[0];
        var second = cumulativeDistributionFunction[1];
        await Assert.That(first).IsEqualTo(FirstBoundary);
        await Assert.That(second).IsEqualTo(SecondBoundary);
        await Assert.That(count).IsEqualTo(NextCount);
    }

    /// <summary>Checks a carry through full and partial bytes, followed by more written bits.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Carry_RunsAcrossByteBoundaries_PreservesAppendPosition()
    {
        const int ByteBits = 8;
        const int PartialBits = 3;
        const int Size = 3;
        Span<byte> output = stackalloc byte[Size];
        output.Fill(byte.MaxValue);
        var sink = new Av1BitSink(output);
        sink.Write(0x7F, ByteBits);
        sink.Write(0xFF, ByteBits);
        sink.Write(0x07, PartialBits);
        sink.Carry(1);
        sink.Write(0x15, ByteBits - PartialBits);

        ReadOnlySpan<byte> expected = [0x80, 0x00, 0x15];
        var matches = output.SequenceEqual(expected);
        await Assert.That(sink.ByteLength).IsEqualTo(Size);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks repeated rank-zero symbols across the two adaptation count thresholds.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Read_RepeatedAdaptiveSymbols_UsesUpdatedContextProbabilities(CancellationToken cancellationToken)
    {
        const int Side = 8;
        const int Colors = 3;
        const byte Index = 2;
        const int TileCapacity = 128;
        Span<byte> tile = stackalloc byte[TileCapacity];
        var writer = new Av1SymbolWriter(tile);
        writer.WriteNonSymmetric(Index, Colors);
        Span<ushort> edge = [0x6CE5, 0x771A, 0x8000];
        Span<ushort> interior = [0x7CAB, 0x7E81, 0x8000];
        var edgeCount = 0;
        var interiorCount = 0;
        for (var diagonal = 1; diagonal < Side + Side - 1; diagonal++)
        {
            if (diagonal < Side)
            {
                EmitZero(ref writer, edge, ref edgeCount);
                for (var point = 1; point < diagonal; point++)
                {
                    EmitZero(ref writer, interior, ref interiorCount);
                }

                EmitZero(ref writer, edge, ref edgeCount);
            }
            else
            {
                for (var point = diagonal - Side + 1; point < Side; point++)
                {
                    EmitZero(ref writer, interior, ref interiorCount);
                }
            }
        }

        var length = writer.Finish();
        var reader = new Av1SymbolReader(tile[..length], adapt: true);
        Span<byte> decoded = stackalloc byte[Side * Side];
        Av1PaletteMap.Read(ref reader, decoded, new(Side, Side), Colors, cancellationToken);
        reader.Finish(cancellationToken);
        await Assert.That(decoded.ContainsAnyExcept(Index)).IsFalse();
    }

    /// <summary>Emits rank zero in the test's ternary alphabet and adjusts its context.</summary>
    /// <param name="writer">The test tile writer.</param>
    /// <param name="cumulativeDistributionFunction">The current ternary probabilities.</param>
    /// <param name="count">The number of previous rank-zero emissions.</param>
    private static void EmitZero(ref Av1SymbolWriter writer, scoped Span<ushort> cumulativeDistributionFunction, scoped ref int count)
    {
        const int InitialRate = 4;
        const int FirstThreshold = 16;
        const int LastThreshold = 32;
        writer.Write(cumulativeDistributionFunction, 0);
        var rate = InitialRate + (count >= FirstThreshold ? 1 : 0) + (count >= LastThreshold ? 1 : 0);
        cumulativeDistributionFunction[0] += (ushort)((Av1SymbolReader.Scale - cumulativeDistributionFunction[0]) >> rate);
        cumulativeDistributionFunction[1] += (ushort)((Av1SymbolReader.Scale - cumulativeDistributionFunction[1]) >> rate);
        count++;
    }
}
