// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using static HyperCodecs.Tests.JpegSamplingTests;

namespace HyperCodecs.Tests;

/// <summary>Checks length-limited JPEG Huffman definitions and their use in complete files.</summary>
public sealed class JpegHuffmanOptimizerTests
{
    /// <summary>The number of possible Huffman symbols.</summary>
    private const int Alphabet = JpegEncoderTables.Alphabet;

    /// <summary>The fixed maximum JPEG code length.</summary>
    private const int CodeLengths = JpegHuffman.CodeLengths;

    /// <summary>The selector and the sixteen DHT starting counts.</summary>
    private const int HeaderBytes = CodeLengths + 1;

    /// <summary>The deterministic seed for generated histograms.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>Checks the exact canonical definition when only one symbol is used.</summary>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task Define_SingleSymbol_UsesOneZeroBit()
    {
        const byte Selector = 0x10;
        const byte Symbol = 0x21;
        Span<uint> frequencies = stackalloc uint[Alphabet];
        frequencies.Clear();
        frequencies[Symbol] = 1;
        Span<byte> output = stackalloc byte[JpegHuffmanOptimizer.MaximumTableBytes];
        var length = JpegHuffmanOptimizer.Define(frequencies, Selector, output);
        ReadOnlySpan<byte> expected = [0x10, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x21];
        await Assert.That(output[..length].SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that a histogram without symbols cannot produce a DHT table.</summary>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task Define_NoSymbols_Throws() =>
        await Assert.That(static () => JpegHuffmanOptimizer.Define([], 0, [])).Throws<ArgumentOutOfRangeException>();

    /// <summary>Exercises long trees and all 256 leaves without using a reference encoder.</summary>
    /// <param name="skew">Whether to use doubling frequencies that need length adjustment.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Define_CompleteOrSkewedHistogram_ProducesCanonicalCodes(bool skew)
    {
        const int UnequalSymbols = 28;
        Span<uint> frequencies = stackalloc uint[Alphabet];
        if (skew)
        {
            frequencies.Clear();
            for (var index = 0; index < UnequalSymbols; index++)
            {
                frequencies[index] = 1U << index;
            }
        }
        else
        {
            frequencies.Fill(1);
        }

        Span<byte> output = stackalloc byte[JpegHuffmanOptimizer.MaximumTableBytes];
        var length = JpegHuffmanOptimizer.Define(frequencies, 0, output);
        var limited = !skew || output[CodeLengths] != 0;
        var valid = IsCanonical(output[..length], frequencies);
        await Assert.That(limited).IsTrue();
        await Assert.That(valid).IsTrue();
    }

    /// <summary>Checks varied table sizes, sparse alphabets and large frequency ratios.</summary>
    /// <param name="cancellationToken">Cancels generation.</param>
    [Test]
    public void Define_GeneratedFrequencies_PreservesEveryUsedSymbol(CancellationToken cancellationToken)
    {
        const int LargestExponent = 31;
        const int Cases = 144;
        Gen.Int[0, LargestExponent].Array[Alphabet].Sample(
            input => IsValidHistogram(input, cancellationToken),
            seed: Seed,
            iter: Cases,
            threads: 1);
    }

    /// <summary>Checks that optimized tables preserve all decoded pixels across restart boundaries.</summary>
    /// <param name="sampling">The chroma sampling mode of both files.</param>
    /// <param name="restart">The interval, or zero if restart markers are disabled.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    [Arguments(JpegChromaSubsampling.Yuv444, 0)]
    [Arguments(JpegChromaSubsampling.Yuv422, 1)]
    [Arguments(JpegChromaSubsampling.Yuv420, 3)]
    public async Task Encode_OptimizedTables_DecodeLikeFixedTables(JpegChromaSubsampling sampling, int restart, CancellationToken cancellationToken)
    {
        const int Width = 73;
        const int Height = 41;
        const int Quality = 75;
        const int PixelSeed = 0x2481;
        ImageSize size = new(Width, Height);
        var source = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(PixelSeed).NextBytes(source);
        var options = new JpegEncodingOptions(Quality, restart);
        var fixedOutput = new ArrayBufferWriter<byte>();
        var optimized = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(source, size, options, sampling, fixedOutput, cancellationToken);
        JpegEncoder.Encode(source, size, options with { OptimizeHuffman = true }, sampling, optimized, cancellationToken);
        var fixedPixels = new byte[source.Length];
        _ = ImageDecoders.Decode(fixedOutput.WrittenMemory, fixedPixels, cancellationToken);
        var decoded = new byte[source.Length];
        var decodedSize = ImageDecoders.Decode(optimized.WrittenMemory, decoded, cancellationToken);
        var fixedTables = GetSegment(fixedOutput.WrittenSpan, JpegMarker.DefineHuffmanTable);
        var optimizedTables = GetSegment(optimized.WrittenSpan, JpegMarker.DefineHuffmanTable);
        var sameTables = optimizedTables.SequenceEqual(fixedTables);

        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(fixedPixels)).IsTrue();
        await Assert.That(sameTables).IsFalse();
    }

    /// <summary>Checks that a single-plane scan omits unused chroma tables and shrinks a flat image.</summary>
    /// <param name="cancellationToken">Cancels processing.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeGray_OptimizedTables_OmitUnusedChroma(CancellationToken cancellationToken)
    {
        const int Side = 256;
        const int Quality = 90;
        const byte Sample = 0xA2;
        ImageSize size = new(Side, Side);
        var gray = new byte[Side * Side];
        gray.AsSpan().Fill(Sample);
        var standard = new ArrayBufferWriter<byte>();
        var optimized = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray(gray, size, Quality, standard, cancellationToken);
        JpegEncoder.EncodeGray(gray, size, new JpegEncodingOptions(Quality, 0) { OptimizeHuffman = true }, optimized, cancellationToken);
        var tables = GetSegment(optimized.WrittenSpan, JpegMarker.DefineHuffmanTable);
        var constantCoefficientTable = tables[..DefinitionBytes(tables)];
        var remainingCoefficientsTable = tables[constantCoefficientTable.Length..];
        var containsOnlyLuma = constantCoefficientTable[0] == 0 && remainingCoefficientsTable[0] == 0x10 && remainingCoefficientsTable.Length == DefinitionBytes(remainingCoefficientsTable);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(optimized.WrittenMemory, output, cancellationToken);

        await Assert.That(containsOnlyLuma).IsTrue();
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(optimized.WrittenCount).IsLessThan(standard.WrittenCount);
        await Assert.That(output[0]).IsEqualTo(Sample);
    }

    /// <summary>Translates generated exponents into sparse symbol counts.</summary>
    /// <param name="input">The exponents, where zero means the symbol is missing.</param>
    /// <param name="cancellationToken">Cancels checking.</param>
    /// <returns>Whether the generated definition covers the counts.</returns>
    private static bool IsValidHistogram(ReadOnlySpan<int> input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<uint> frequencies = stackalloc uint[Alphabet];
        for (var symbol = 0; symbol < input.Length; symbol++)
        {
            frequencies[symbol] = input[symbol] == 0 ? 0U : 1U << input[symbol];
        }

        frequencies[0] = 1;
        Span<byte> output = stackalloc byte[JpegHuffmanOptimizer.MaximumTableBytes];
        var length = JpegHuffmanOptimizer.Define(frequencies, 0, output);
        return IsCanonical(output[..length], frequencies);
    }

    /// <summary>Independently walks canonical codes and checks that only observed symbols get a code.</summary>
    /// <param name="definition">The generated DHT table.</param>
    /// <param name="frequencies">The expected set of symbols.</param>
    /// <returns>Whether every code is valid and every used symbol occurs once.</returns>
    private static bool IsCanonical(ReadOnlySpan<byte> definition, ReadOnlySpan<uint> frequencies)
    {
        Span<bool> seen = stackalloc bool[Alphabet];
        seen.Clear();
        var position = HeaderBytes;
        var code = 0;
        for (var length = 1; length <= CodeLengths; length++)
        {
            var count = definition[length];
            if (count != 0 && code + count > (1 << length) - 1)
            {
                return false;
            }

            var symbols = definition.Slice(position, count);
            foreach (var symbol in symbols)
            {
                if (seen[symbol] || frequencies[symbol] == 0)
                {
                    return false;
                }

                seen[symbol] = true;
            }

            position += count;
            code = (code + count) << 1;
        }

        return position == definition.Length && HasAllSymbols(frequencies, seen);
    }

    /// <summary>Checks that each positive count has a corresponding DHT symbol.</summary>
    /// <param name="frequencies">The histogram used to build the table.</param>
    /// <param name="seen">The symbols seen while validating the DHT segment.</param>
    /// <returns>Whether all required symbols are present.</returns>
    private static bool HasAllSymbols(ReadOnlySpan<uint> frequencies, ReadOnlySpan<bool> seen)
    {
        for (var index = 0; index < frequencies.Length; index++)
        {
            if (seen[index] != (frequencies[index] != 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the byte count of the first table definition in a DHT segment.</summary>
    /// <param name="source">The bytes starting at a DHT selector.</param>
    /// <returns>The header length plus the number of symbols.</returns>
    private static int DefinitionBytes(ReadOnlySpan<byte> source)
    {
        var length = HeaderBytes;
        foreach (var count in source[1..HeaderBytes])
        {
            length += count;
        }

        return length;
    }
}
