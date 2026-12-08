// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks T.6 codewords independently of decoding and exercises generated bilevel round trips.</summary>
public sealed class CcittGroup4EncoderTests
{
    /// <summary>The largest generated scan line, including cases with a partial last byte.</summary>
    private const int MaximumWidth = 97;

    /// <summary>The largest generated number of rows.</summary>
    private const int MaximumHeight = 67;

    /// <summary>The number of generated round trips.</summary>
    private const int GeneratedCases = 128;

    /// <summary>The fixed seed used to reproduce generated cases.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Checks exact T.6 Table 1 mode codes followed by the §2.4.1 end marker.</summary>
    /// <param name="input">The packed input in hexadecimal.</param>
    /// <param name="width">The number of actual columns, excluding padding.</param>
    /// <param name="height">The number of scan lines.</param>
    /// <param name="expected">The expected bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00", 1, 1, "80080080")]
    [Arguments("80", 1, 1, "50010010")]
    [Arguments("FF", 8, 1, "26A280080080")]
    [Arguments("8000", 8, 2, "26AA30010010")]
    public async Task Encode_KnownChangingElements_ProducesExactGroup4Bytes(string input, int width, int height, string expected, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        CcittGroup4Encoder.Encode(Convert.FromHexString(input), new(width, height), writer, cancellationToken);
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(expected);
    }

    /// <summary>Checks that the budget includes the full end marker and output padding without changing the coded bytes.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The inclusive bound and output assertions.</returns>
    [Test]
    public async Task TryEncodeAtMost_FinishedBlockSize_AcceptsOnlyAnExactOrLargerBudget(CancellationToken token)
    {
        const int Width = 321;
        const int Height = 115;
        const int SeedValue = 4951;
        var size = new ImageSize(Width, Height);
        var options = new CcittFaxOptions(size, CcittFaxCompression.Group4, false);
        var pixels = new byte[options.PackedByteCount];
        new SeededRandom(SeedValue).NextBytes(pixels);
        ArrayBufferWriter<byte> unrestricted = new();
        ArrayBufferWriter<byte> exact = new();
        ArrayBufferWriter<byte> shortOutput = new();
        CcittGroup4Encoder.Encode(pixels, size, unrestricted, token);
        var fits = CcittGroup4Encoder.TryEncodeAtMost(pixels, size, true, exact, unrestricted.WrittenCount, token);
        var doesNotFit = CcittGroup4Encoder.TryEncodeAtMost(pixels, size, true, shortOutput, unrestricted.WrittenCount - 1, token);
        var impossible = CcittGroup4Encoder.TryEncodeAtMost(pixels, size, true, shortOutput, 0, token);

        await Assert.That(fits && !doesNotFit && !impossible).IsTrue();
        await Assert.That(exact.WrittenSpan.SequenceEqual(unrestricted.WrittenSpan)).IsTrue();
    }

    /// <summary>Checks that a long codeword can emit two bytes across a writer refill.</summary>
    /// <param name="cancellationToken">Cancels committing the bytes.</param>
    /// <returns>A task that completes after comparing the padded byte sequence.</returns>
    [Test]
    public async Task Write_LongCodeFillsTwoBytes_RefillsAndPreservesTheTail(CancellationToken cancellationToken)
    {
        const ushort sevenBits = 0b1101_0101;
        var writer = new ArrayBufferWriter<byte>(1);
        var output = new FaxBitOutput<ArrayBufferWriter<byte>>(writer, leastSignificantBitFirst: false, cancellationToken);
        output.Write(sevenBits);
        output.Write(ushort.MaxValue);
        output.Finish();

        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo("ABFFFC");
    }

    /// <summary>Checks that refills update the caller's pooled writer and preserve all committed bytes.</summary>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task that verifies the payload before and after reset.</returns>
    [Test]
    public async Task Write_PooledWriter_PreservesBytesAcrossGrowth(CancellationToken cancellationToken)
    {
        const int SampleCount = 257;
        const ushort Codeword = 0x1A5;
        const byte Sample = 0xA5;
        using var writer = new FaxPayloadBuffer(1);
        var output = new FaxBitOutput<FaxPayloadBuffer>(writer, leastSignificantBitFirst: false, cancellationToken);
        for (var index = 0; index < SampleCount; index++)
        {
            output.Write(Codeword);
        }

        output.Finish();
        await Assert.That(writer.WrittenSpan.Length).IsEqualTo(SampleCount);
        await Assert.That(writer.WrittenSpan.ContainsAnyExcept(Sample)).IsFalse();
        writer.Reset();
        await Assert.That(writer.WrittenSpan.IsEmpty).IsTrue();
    }

    /// <summary>Verifies that both colors can use repeated 2560-pixel make-up codes.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_LongRuns_RoundTripsBothColors(CancellationToken cancellationToken)
    {
        const int width = 6_201;
        const int height = 2;
        var size = new ImageSize(width, height);
        var options = new CcittFaxOptions(size, CcittFaxCompression.Group4, false);
        var pixels = new byte[options.PackedByteCount];
        pixels.AsSpan(0, options.RowBytes).Fill(byte.MaxValue);
        await AssertRoundTripAsync(new(size, pixels), cancellationToken);
    }

    /// <summary>Rejects short input without committing a partial block.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TruncatedRows_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => CcittGroup4Encoder.Encode([], new(1, 1), writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Honors cancellation before any encoded bytes are committed.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_CancelledBeforeWriting_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => CcittGroup4Encoder.Encode([0], new(1, 1), writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Round-trips generated row sizes, patterns, and unused padding bits.</summary>
    /// <param name="cancellationToken">Cancels the generated round trips.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Encode_GeneratedPackedRows_RoundTripsWithExactBlockEnd(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[PackedLength(size)].Select(pixels => new GeneratedBitmap(size, pixels)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);

    /// <summary>Returns the length of the generated packed scan lines.</summary>
    /// <param name="size">The dimensions supplied by the generator.</param>
    /// <returns>The total number of bytes in the bitmap.</returns>
    private static int PackedLength(ImageSize size) => new CcittFaxOptions(size, CcittFaxCompression.Group4, false).PackedByteCount;

    /// <summary>Checks the packed samples and verifies that the block ends immediately after its marker and padding.</summary>
    /// <param name="bitmap">The dimensions and packed input.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(GeneratedBitmap bitmap, CancellationToken cancellationToken)
    {
        var (size, pixels) = bitmap;
        var writer = new ArrayBufferWriter<byte>();
        CcittGroup4Encoder.Encode(pixels, size, writer, cancellationToken);
        var decoded = new byte[pixels.Length];
        var consumed = CcittFax.DecodeModifiedModifiedRead(writer.WrittenSpan, decoded, size, requireEndOfBlock: true, cancellationToken);
        var expected = pixels.AsSpan().ToArray();
        ClearPadding(expected, size);
        await Assert.That(consumed).IsEqualTo(writer.WrittenCount);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Clears padding bits for comparison with the decoder's canonical packed rows.</summary>
    /// <param name="pixels">The expected packed scan lines.</param>
    /// <param name="size">The dimensions of the packed bitmap.</param>
    private static void ClearPadding(Span<byte> pixels, ImageSize size)
    {
        var trailing = size.Width & FaxBits.ByteMask;
        if (trailing == 0)
        {
            return;
        }

        var stride = new CcittFaxOptions(size, CcittFaxCompression.Group4, false).RowBytes;
        var mask = (byte)(byte.MaxValue << (FaxBits.BitsPerByte - trailing));
        for (var index = stride - 1; index < pixels.Length; index += stride)
        {
            pixels[index] &= mask;
        }
    }

    /// <summary>Pairs one generated shape with its black and white samples.</summary>
    /// <param name="Size">The number of columns and rows.</param>
    /// <param name="Pixels">The byte-aligned scan lines.</param>
    private sealed record GeneratedBitmap(ImageSize Size, byte[] Pixels);
}
