// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Webp;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks RFC 6386 arithmetic output across carries and writer boundaries.</summary>
public sealed class Vp8BooleanWriterTests
{
    /// <summary>The samples needed to cross several streamed output spans.</summary>
    private const int SymbolCount = 32_768;

    /// <summary>Verifies the calculated left endpoint of a one-symbol partition.</summary>
    /// <returns>A task representing verification.</returns>
    [Test]
    public async Task Finish_OneAtMaximumProbability_WritesLeftEndpoint()
    {
        const int Capacity = 4;
        Span<byte> buffer = stackalloc byte[Capacity];
        var writer = new Vp8BoolWriter(buffer);
        writer.Write(true, byte.MaxValue);
        var written = writer.Finish();
        var matches = buffer.SequenceEqual<byte>([0xFE, 0x00, 0x00, 0x00]);
        await Assert.That(written).IsEqualTo(Capacity);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks that a partition that outgrows its fixed span is refused.</summary>
    /// <returns>A task representing verification.</returns>
    [Test]
    public async Task Write_PastFixedCapacity_ThrowsArgumentOutOfRange() => await Assert.That(static () => FillFixedSpan()).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks that fragmented writes and a fixed span produce the same boolean sequence.</summary>
    /// <param name="cancellationToken">Cancels the repeated symbol writes and reads.</param>
    /// <returns>A task representing verification.</returns>
    [Test]
    public async Task Finish_VariedProbabilities_RoundTripsAcrossSpans(CancellationToken cancellationToken)
    {
        const int Seed = 9281;
        var output = new byte[SymbolCount + sizeof(int)];
        var destination = new ArrayBufferWriter<byte>();
        var stream = new Vp8BoolWriter(destination);
        var fixedSpan = new Vp8BoolWriter(output);
        WriteSymbols(ref stream, Seed, cancellationToken);
        WriteSymbols(ref fixedSpan, Seed, cancellationToken);
        _ = stream.Finish();
        var length = fixedSpan.Finish();
        await Assert.That(destination.WrittenSpan.SequenceEqual(output.AsSpan(0, length))).IsTrue();
        await Assert.That(ReadSymbols(destination.WrittenSpan, Seed, cancellationToken)).IsTrue();
    }

    /// <summary>Writes many unlikely symbols into a two-byte span.</summary>
    /// <returns>Never returns normally.</returns>
    private static bool FillFixedSpan()
    {
        const int Capacity = 2;
        var writer = new Vp8BoolWriter(new byte[Capacity]);
        for (var index = 0; index < SymbolCount; index++)
        {
            writer.Write(false, 1);
        }

        return true;
    }

    /// <summary>Writes a repeatable sequence of varying probabilities and symbols.</summary>
    /// <param name="writer">The boolean writer under test.</param>
    /// <param name="seed">The repeatable sequence seed.</param>
    /// <param name="cancellationToken">Cancels the symbol loop.</param>
    private static void WriteSymbols(scoped ref Vp8BoolWriter writer, int seed, CancellationToken cancellationToken)
    {
        const int BooleanValues = 2;
        var random = new SeededRandom(seed);
        for (var index = 0; index < SymbolCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var probability = random.Next(1, byte.MaxValue + 1);
            writer.Write(random.Next(BooleanValues) != 0, probability);
        }
    }

    /// <summary>Checks the symbols with the VP8 boolean reader.</summary>
    /// <param name="partition">The finalized bytes.</param>
    /// <param name="seed">The source sequence seed.</param>
    /// <param name="cancellationToken">Cancels the symbol loop.</param>
    /// <returns>Whether the decoder reads every original symbol.</returns>
    private static bool ReadSymbols(ReadOnlySpan<byte> partition, int seed, CancellationToken cancellationToken)
    {
        const int BooleanValues = 2;
        var reader = new Vp8Boolean(partition);
        var random = new SeededRandom(seed);
        for (var index = 0; index < SymbolCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var probability = random.Next(1, byte.MaxValue + 1);
            if (reader.Read(probability) != random.Next(BooleanValues))
            {
                return false;
            }
        }

        return true;
    }
}
