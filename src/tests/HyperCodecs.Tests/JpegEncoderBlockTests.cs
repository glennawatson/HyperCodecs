// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks sequential JPEG coefficient order, zero runs and block boundaries.</summary>
public sealed class JpegEncoderBlockTests
{
    /// <summary>The number of quantised coefficients in one block.</summary>
    private const int Block = JpegDiscreteCosineTransformOrder.Coefficients;

    /// <summary>The upper magnitude in T.81 Table F.2.</summary>
    private const int MaximumDetail = 1_023;

    /// <summary>The number of generated patterns across both canonical table pairs.</summary>
    private const int Cases = 256;

    /// <summary>A buffer large enough to write any scan byte but short enough to force frequent flushes.</summary>
    private const int BufferSize = 17;

    /// <summary>The deterministic seed for signed coefficients and zero positions.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>Checks that subsampling rounds signed box averages and preserves the neighbouring tile.</summary>
    /// <param name="vectorized">Whether to reduce four sample boxes at a time.</param>
    /// <returns>A task representing the comparisons.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReduceChromaTile_OneOrTwoRows_RoundsTheBoxAverage(bool vectorized)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        const int VerticalPair = 2;
        ReadOnlySpan<float> source = [1, 0, 3, 2, 0, -1, -3, -2, 3, 4, 5, 6, -4, -5, -6, -7];
        ReadOnlySpan<float> horizontal = [1, 3, 0, -2, 0, 0, 0, 0];
        ReadOnlySpan<float> square = [2, 4, -2, -4, 0, 0, 0, 0];
        Span<float> destination = stackalloc float[Side];
        destination.Clear();
        JpegEncoderChroma.ReduceTile(source[..Side], destination, 1, vectorized);
        var horizontalMatches = destination.SequenceEqual(horizontal);
        JpegEncoderChroma.ReduceTile(source, destination, VerticalPair, vectorized);
        var squareMatches = destination.SequenceEqual(square);
        await Assert.That(horizontalMatches).IsTrue();
        await Assert.That(squareMatches).IsTrue();
    }

    /// <summary>Checks the average, EOB and padding bits of an empty block against Annex K.</summary>
    /// <param name="pair">The table pair to use.</param>
    /// <param name="expectedByte">The expected bits including one-bit padding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0, 0x2B)]
    [Arguments(1, 0x0F)]
    public async Task Write_EmptyBlock_MatchesCanonicalBits(int pair, int expectedByte)
    {
        Span<int> coefficients = stackalloc int[Block];
        coefficients.Clear();
        var destination = new ArrayBufferWriter<byte>();
        WriteBlocks(coefficients, 1, pair, destination);
        await Assert.That(destination.WrittenCount).IsEqualTo(1);
        await Assert.That((int)destination.WrittenSpan[0]).IsEqualTo(expectedByte);
    }

    /// <summary>Checks every possible isolated run, including a nonzero final coefficient without EOB.</summary>
    /// <param name="pair">The table pair to use.</param>
    /// <param name="cancellationToken">Cancels the test between runs.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Write_EveryIsolatedDetailPosition_DecodesWithoutExtraSymbols(int pair, CancellationToken cancellationToken)
    {
        var input = new int[Block + Block];
        input[0] = -MaximumDetail;
        input[Block] = MaximumDetail;
        var destination = new ArrayBufferWriter<byte>();
        for (var position = 1; position < Block; position++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = JpegDiscreteCosineTransformOrder.Zigzag[position];
            input[index] = MaximumDetail;
            input[Block + index] = -MaximumDetail;
            destination.ResetWrittenCount();
            WriteBlocks(input, JpegEncoderTables.TablePairs, pair, destination);
            var roundTrips = DecodeBlocks(destination.WrittenSpan, input, pair);
            await Assert.That(roundTrips).IsTrue();
            input[index] = 0;
            input[Block + index] = 0;
        }
    }

    /// <summary>Checks generated sparse and dense patterns of signed coefficients.</summary>
    /// <param name="cancellationToken">Cancels between generated inputs.</param>
    [Test]
    public void Write_GeneratedCoefficientPatterns_PreservesData(CancellationToken cancellationToken)
    {
        var generated = Gen.Select(
            Gen.Int[-MaximumDetail, MaximumDetail].Array[Block],
            Gen.ULong,
            Gen.Int[0, 1],
            static (coefficients, mask, pair) => new GeneratedBlock(coefficients, mask, pair));
        generated.Sample(block => CheckGenerated(block, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Uses the generated mask to select which natural-order coefficients remain nonzero.</summary>
    /// <param name="block">The generated block data.</param>
    /// <param name="cancellationToken">Cancels checking.</param>
    /// <returns>Whether the expected coefficients round trip.</returns>
    private static bool CheckGenerated(GeneratedBlock block, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        for (var index = 1; index < block.Coefficients.Length; index++)
        {
            if ((block.Mask & (1UL << index)) == 0)
            {
                block.Coefficients[index] = 0;
            }
        }

        var destination = new ArrayBufferWriter<byte>();
        WriteBlocks(block.Coefficients, 1, block.Pair, destination);
        return DecodeBlocks(destination.WrittenSpan, block.Coefficients, block.Pair);
    }

    /// <summary>Writes one or more blocks with the same predictor and then pads the scan.</summary>
    /// <param name="input">The test blocks in natural order.</param>
    /// <param name="blocks">The number of test blocks.</param>
    /// <param name="pair">The test table pair.</param>
    /// <param name="destination">The byte writer to append to.</param>
    private static void WriteBlocks(ReadOnlySpan<int> input, int blocks, int pair, ArrayBufferWriter<byte> destination)
    {
        Span<byte> scratch = stackalloc byte[BufferSize];
        var writer = new JpegHuffmanBitSink<IBufferWriter<byte>>(new(destination, scratch), JpegEncoderTables.HuffmanCodes);
        var predictor = 0;
        for (var block = 0; block < blocks; block++)
        {
            JpegEncoderBlock.Write(ref writer, input.Slice(block * Block, Block), pair, ref predictor);
        }

        writer.Finish();
    }

    /// <summary>Checks the coefficients using the sequential entropy reader and validates padding.</summary>
    /// <param name="input">The encoded and byte-stuffed entropy bytes.</param>
    /// <param name="expected">The natural-order coefficients before encoding.</param>
    /// <param name="pair">The test table pair.</param>
    /// <returns>Whether the scan decodes without changing coefficients or leaving bytes unread.</returns>
    private static bool DecodeBlocks(ReadOnlySpan<byte> input, ReadOnlySpan<int> expected, int pair)
    {
        var ranges = new JpegHuffmanRange[JpegHuffman.TableCount * JpegHuffman.CodeLengths];
        var symbols = new byte[JpegHuffman.TableCount * JpegHuffman.SymbolsPerTable];
        var prefixes = new ushort[JpegHuffman.TableCount * JpegHuffman.PrefixEntries];
        var tables = new JpegHuffmanTables(ranges, symbols, prefixes, 0)
            .Define(JpegEncoderTables.HuffmanDefinition(pair), 0)
            .Define(JpegEncoderTables.HuffmanDefinition(pair + JpegEncoderTables.TablePairs), 0);
        var spectral = new JpegDiscreteCosineTransformSpectral(0, Block - 1, 0, 0);
        var bits = new JpegEntropyBits(input);
        Span<int> block = stackalloc int[Block];
        var predictor = 0;
        var emptyBlocks = 0;
        while (!expected.IsEmpty)
        {
            block.Clear();
            JpegDiscreteCosineTransformCoefficients.ReadAverage(ref bits, tables, pair, spectral, ref predictor, ref block[0]);
            JpegDiscreteCosineTransformCoefficients.ReadDetail(ref bits, tables, pair + JpegHuffman.TablesPerClass, spectral, block, ref emptyBlocks, progressive: false);
            if (!block.SequenceEqual(expected[..Block]))
            {
                return false;
            }

            expected = expected[Block..];
        }

        bits.Finish();
        return bits.Consumed == input.Length;
    }

    /// <summary>Stores the inputs for a generated entropy block.</summary>
    /// <param name="Coefficients">The generated natural-order samples.</param>
    /// <param name="Mask">The selected nonzero positions.</param>
    /// <param name="Pair">The table pair.</param>
    private sealed record GeneratedBlock(int[] Coefficients, ulong Mask, int Pair);
}
