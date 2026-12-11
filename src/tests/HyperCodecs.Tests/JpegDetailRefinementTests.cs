// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks entropy ordering and bounded correction buffering in a refinement scan.</summary>
public sealed class JpegDetailRefinementTests
{
    /// <summary>The start of the luminance detail codes in the combined Huffman bank.</summary>
    private const int DetailOffset = JpegEncoderTables.TablePairs * JpegEncoderTables.Alphabet;

    /// <summary>Checks both classifiers agree on the significant, history and correction masks of a band.</summary>
    /// <param name="vectorized">Whether to classify several coefficients at a time.</param>
    /// <returns>A task representing the mask assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Classify_MixedBand_SeparatesNewAndOldCoefficients(bool vectorized)
    {
        const int BlockSize = JpegDiscreteCosineTransformOrder.Coefficients;
        const ulong Significant = 0b11100;
        const ulong Old = 0b11000;
        const ulong Correction = 0b10000;
        const byte LastIncluded = 4;
        const byte PriorApproximation = 2;
        ReadOnlySpan<short> coefficients = [0, -1, -2, 4, -6, 8];
        Span<short> block = stackalloc short[BlockSize];
        block.Clear();
        coefficients.CopyTo(block);
        var band = new JpegEncoderBand(1, LastIncluded) { Approximation = new(0, 1) };
        var initial = JpegDetailRefinementMasks.Classify(block, band, vectorized);
        var refinement = JpegDetailRefinementMasks.Classify(block, band with { Approximation = new(PriorApproximation, 1) }, vectorized);
        await Assert.That(initial).IsEqualTo(new(Significant, 0, 0));
        await Assert.That(refinement).IsEqualTo(new(Significant, Old, Correction));
    }

    /// <summary>Checks that a ZRL consumes precisely the corrections before its sixteenth zero.</summary>
    /// <returns>A task representing the exact entropy-byte comparison.</returns>
    [Test]
    public async Task WriteBlock_ZrlAndNegativeCoefficient_KeepCorrectionsInOrder()
    {
        const int FirstOld = 6;
        const int MiddleOld = 10;
        const int AfterZeroRunLength = 24;
        const int NewPosition = 25;
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        const int ScratchBytes = 16;
        const int ZeroRunSymbol = 0xF0;
        const short OneCorrection = 3;
        const short NoCorrection = 2;
        const uint FirstCorrectionBits = 0b10;
        const int FirstCorrectionLength = 2;
        Span<short> block = stackalloc short[Block];
        block.Clear();
        block[FirstOld] = -OneCorrection;
        block[MiddleOld] = NoCorrection;
        block[AfterZeroRunLength] = OneCorrection;
        block[NewPosition] = -1;
        block[^1] = OneCorrection;
        var band = JpegEncoderBand.HighDetail with { Approximation = new(1, 0) };
        var codes = JpegEncoderTables.HuffmanCodes;
        var actual = new ArrayBufferWriter<byte>();
        Span<byte> scratch = stackalloc byte[ScratchBytes];
        var sink = new JpegHuffmanBitSink<IBufferWriter<byte>>(new(actual, scratch), codes);
        SelectLuma(ref sink);
        scoped JpegDetailEndRun run = default;
        JpegDetailRefinement.WriteBlock(ref sink, block, JpegDetailRefinementMasks.Classify(block, band), new(band, 0, 1), ref run);
        sink.Finish();

        var expected = new ArrayBufferWriter<byte>();
        var writer = new JpegEntropyWriter<IBufferWriter<byte>>(expected, scratch);
        writer.Write(codes[DetailOffset + ZeroRunSymbol], 0, 0);
        writer.WriteBits(FirstCorrectionBits, FirstCorrectionLength);
        writer.Write(codes[DetailOffset + 1], 0, 1);
        writer.WriteBits(1, 1);
        writer.Write(codes[DetailOffset], 0, 0);
        writer.WriteBits(1, 1);
        writer.Finish();
        await Assert.That(actual.WrittenSpan.SequenceEqual(expected.WrittenSpan)).IsTrue();
    }

    /// <summary>Checks an empty group followed by raw bits with a leading zero spanning two entropy words.</summary>
    /// <returns>A task representing the byte comparison.</returns>
    [Test]
    public async Task WriteCorrectionBits_FullBand_PreservesLeadingBitsAndStuffing()
    {
        const int Length = 58;
        const int ScratchBytes = 16;
        const ulong Mask = (1UL << Length) - 1;
        var output = new ArrayBufferWriter<byte>();
        Span<byte> scratch = stackalloc byte[ScratchBytes];
        var sink = new JpegHuffmanBitSink<IBufferWriter<byte>>(new(output, scratch), []);
        JpegDetailCorrectionBits.Write(ref sink, JpegDetailCorrectionBits.Pack(0, 0));
        JpegDetailCorrectionBits.Write(ref sink, JpegDetailCorrectionBits.Pack(Mask, Mask & ~1UL));
        sink.Finish();
        ReadOnlySpan<byte> stuffed = [0x7F, 0xFF, 0, 0xFF, 0, 0xFF, 0, 0xFF, 0, 0xFF, 0, 0xFF, 0, 0xFF, 0];
        await Assert.That(output.WrittenSpan.SequenceEqual(stuffed)).IsTrue();
    }

    /// <summary>Checks that correction scratch limits the current run without discarding its following blocks.</summary>
    /// <returns>A task representing the Huffman-count checks.</returns>
    [Test]
    public async Task Delay_FullCorrectionBuffer_EndsTheRunBeforeContinuing()
    {
        const int BufferedWords = 64;
        const int RunsOf64 = 0x60;
        Span<uint> frequencies = stackalloc uint[JpegEncoderTables.HuffmanEntries];
        frequencies.Clear();
        var sink = new JpegHuffmanFrequencySink(frequencies);
        SelectLuma(ref sink);
        scoped JpegDetailEndRun run = default;
        for (var block = 0; block < BufferedWords; block++)
        {
            run.Delay(ref sink, JpegProgressiveDetail.LongestRun, 1, 1);
        }

        run.Delay(ref sink, JpegProgressiveDetail.LongestRun, 0, 0);
        run.Flush(ref sink);
        var full = frequencies[DetailOffset + RunsOf64];
        var remaining = frequencies[DetailOffset];
        await Assert.That(full).IsEqualTo(1U);
        await Assert.That(remaining).IsEqualTo(1U);
    }

    /// <summary>Selects the first detail table without boxing a ref struct sink.</summary>
    /// <typeparam name="TSink">The entropy or histogram sink.</typeparam>
    /// <param name="sink">The sink to configure.</param>
    private static void SelectLuma<TSink>(scoped ref TSink sink)
        where TSink : IJpegHuffmanSink, allows ref struct => sink.SelectDetail(0);
}
