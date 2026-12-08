// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.Compression;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Verifies PDF LZW stream boundaries, code widths and predict-then-compress use.</summary>
public sealed class PdfLzwTests
{
    /// <summary>The number of low-byte values used in the independent literal stream.</summary>
    private const int LiteralsPerGroup = 128;

    /// <summary>The width at which LZW first has to widen a code.</summary>
    private const int NineBits = 9;

    /// <summary>The second width at which LZW has to widen a code.</summary>
    private const int TenBits = 10;

    /// <summary>The final width at which LZW has to widen a code.</summary>
    private const int ElevenBits = 11;

    /// <summary>Gets the uncompressed data in ISO 32000-2 Table 7.</summary>
    private static ReadOnlySpan<byte> StandardInput => "-----A---B"u8;

    /// <summary>Gets the corresponding bytes in ISO 32000-2 7.4.4.2 Example 2.</summary>
    private static ReadOnlySpan<byte> StandardEncoding => [0x80, 0x0B, 0x60, 0x50, 0x22, 0x0C, 0x0C, 0x85, 0x01];

    /// <summary>Checks both directions against the PDF standard's forward-code example.</summary>
    /// <param name="earlyChange">The PDF EarlyChange setting.</param>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task StandardExample_MatchesNormativeWireBytes(int earlyChange, CancellationToken token)
    {
        var actual = new byte[PdfLzw.GetEncodedLength(StandardInput, earlyChange, token)];
        await Assert.That(PdfLzw.Encode(StandardInput, actual, earlyChange, token)).IsEqualTo(StandardEncoding.Length);
        await Assert.That(actual.AsSpan().SequenceEqual(StandardEncoding)).IsTrue();
        var restored = new byte[StandardInput.Length + 1];
        restored[^1] = byte.MaxValue;
        var length = PdfLzw.Decode(StandardEncoding, restored, earlyChange, token);
        await Assert.That(length).IsEqualTo(StandardInput.Length);
        await Assert.That(restored.AsSpan(0, length).SequenceEqual(StandardInput)).IsTrue();
        await Assert.That(restored[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Checks that a boundary applies to the first code after the widening, even if that code is EOD.</summary>
    /// <param name="width">The width just before the transition.</param>
    /// <param name="earlyChange">The PDF EarlyChange setting.</param>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(NineBits, 0)]
    [Arguments(NineBits, 1)]
    [Arguments(TenBits, 0)]
    [Arguments(TenBits, 1)]
    [Arguments(ElevenBits, 0)]
    [Arguments(ElevenBits, 1)]
    public async Task WidthTransition_ChangesTheEndCodeAndNextLiteral(int width, int earlyChange, CancellationToken token)
    {
        var boundary = (1 << width) - LzwCode.End - earlyChange;
        for (var length = boundary - 1; length <= boundary + 1; length++)
        {
            var samples = BuildDistinctPairs(length);
            var encoded = WriteExpectedLiterals(samples, earlyChange);
            var actual = new byte[PdfLzw.GetEncodedLength(samples, earlyChange, token)];
            await Assert.That(PdfLzw.Encode(samples, actual, earlyChange, token)).IsEqualTo(encoded.Length);
            await Assert.That(actual.AsSpan().SequenceEqual(encoded)).IsTrue();
            var restored = new byte[length];
            await Assert.That(PdfLzw.Decode(encoded, restored, earlyChange, token)).IsEqualTo(length);
            await Assert.That(restored.AsSpan().SequenceEqual(samples)).IsTrue();
        }
    }

    /// <summary>Exercises full dictionary resets with incompressible data and packed/compressed image rows.</summary>
    /// <param name="earlyChange">The PDF EarlyChange setting.</param>
    /// <param name="token">Cancels decoding or encoding.</param>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public void RoundTrip_GeneratedPredictorBytes_SurviveMultipleClears(int earlyChange, CancellationToken token)
    {
        const int Rows = 16;
        const int Columns = 769;
        const int Cases = 50;
        var options = new PdfPredictorOptions(PdfImagePredictor.PngOptimum, Columns, 1, PdfPredictorLayout.ByteBits);
        Gen.Byte.Array[Columns * Rows].Sample(bytes => RoundTrip(bytes, options, earlyChange, token), iter: Cases, threads: 1);
    }

    /// <summary>Checks the encoder's valid representation of an empty input.</summary>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyStream_WritesOnlyClearAndEnd(CancellationToken token)
    {
        var encoded = new byte[PdfLzw.GetEncodedLength([], 1, token)];
        ReadOnlyMemory<byte> expected = new byte[] { 0x80, 0x40, 0x40 };
        await Assert.That(PdfLzw.Encode([], encoded, 1, token)).IsEqualTo(expected.Length);
        await Assert.That(encoded.AsSpan().SequenceEqual(expected.Span)).IsTrue();
        await Assert.That(PdfLzw.Decode(encoded, [], 1, token)).IsEqualTo(0);
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(StandardEncoding);
        PdfLzw.EncodeTo([], ref writer, 1, token);
        await Assert.That(writer.WrittenSpan[..StandardEncoding.Length].SequenceEqual(StandardEncoding)).IsTrue();
        await Assert.That(writer.WrittenSpan[StandardEncoding.Length..].SequenceEqual(expected.Span)).IsTrue();
    }

    /// <summary>Rejects undefined codes, invalid framing, missing ends, and excessive expansion.</summary>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidStreams_ThrowForFramingOrOutputBoundary(CancellationToken token)
    {
        const int MissingClear = 0;
        const int UnknownString = LzwCode.FirstString + 1;
        var output = new byte[StandardInput.Length];
        await Assert.That(() => PdfLzw.Decode(BuildCodes(MissingClear, LzwCode.End), output, 1, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfLzw.Decode(BuildCodes(LzwCode.Clear, UnknownString, LzwCode.End), output, 1, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfLzw.Decode(BuildCodes(LzwCode.Clear, LzwCode.FirstString, LzwCode.End), output, 1, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfLzw.Decode(StandardEncoding[..^1], output, 1, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfLzw.Decode([0x80, 0x40, 0x41], output, 1, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfLzw.Decode([0x80, 0x40, 0x40, 0], output, 1, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfLzw.Decode(StandardEncoding, output.AsSpan(0, 1), 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a literal code that has no room left in the output.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LiteralPastTheOutput_ThrowsInvalidData(CancellationToken token)
    {
        var output = new byte[1];

        await Assert.That(() => PdfLzw.Decode(BuildCodes(LzwCode.Clear, 'A', 'B', LzwCode.End), output, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a missing writer or buffer before any work.</summary>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullDestination_ThrowsArgumentNull(CancellationToken token)
    {
        var writer = TestArguments.Null<ArrayBufferWriter<byte>>();
        var buffer = TestArguments.Null<ReadableBuffer>();

        await Assert.That(() => PdfLzw.EncodeTo([], ref writer, 1, token)).Throws<ArgumentNullException>();
        await Assert.That(() => PdfLzw.DecodeAvailable([], ref buffer, 1, token)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks recovery when control codes are absent or an undefined code ends otherwise readable data.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAvailable_AppendsReadablePrefixAndReportsUndefinedCodes(CancellationToken token)
    {
        const int UndefinedString = LzwCode.FirstString + 2;
        var output = new ReadableBuffer();
        var encoded = BuildCodes('A', LzwCode.FirstString, UndefinedString);
        await Assert.That(PdfLzw.DecodeAvailable(encoded, ref output, 1, token)).IsFalse();
        await Assert.That(output.WrittenSpan.SequenceEqual("AAA"u8)).IsTrue();

        encoded = BuildCodes('B', LzwCode.FirstString, LzwCode.Clear, 'C', LzwCode.FirstString);
        await Assert.That(PdfLzw.DecodeAvailable(encoded, ref output, 1, token)).IsTrue();
        await Assert.That(output.WrittenSpan.SequenceEqual("AAABBBCCC"u8)).IsTrue();
    }

    /// <summary>Rejects invalid widths, insufficient buffers, overlap and cancelled requests.</summary>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidArguments_ThrowBeforeUnsafeProcessing(CancellationToken token)
    {
        var shared = StandardEncoding.ToArray();
        var canceled = new CancellationToken(canceled: true);
        await Assert.That(() => PdfLzw.GetEncodedLength([], -1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => PdfLzw.GetMaximumEncodedLength(int.MaxValue)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfLzw.Encode(StandardInput, [], 1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfLzw.Encode(StandardInput, [0], 1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfLzw.Encode(shared, shared, 1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfLzw.Decode(shared, shared, 1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfLzw.GetEncodedLength([], 1, canceled)).Throws<OperationCanceledException>();
        await Assert.That(() => PdfLzw.Decode(StandardEncoding, [], 1, canceled)).Throws<OperationCanceledException>();
    }

    /// <summary>Generates literal bytes with no repeated transition before the last widening threshold.</summary>
    /// <param name="length">The desired byte count.</param>
    /// <returns>The literal sequence.</returns>
    private static byte[] BuildDistinctPairs(int length)
    {
        var samples = new byte[length];
        for (var offset = 0; offset < samples.Length; offset++)
        {
            var pair = offset >> 1;
            samples[offset] = (byte)((offset & 1) == 0 ? LiteralsPerGroup + (pair / LiteralsPerGroup) : pair % LiteralsPerGroup);
        }

        return samples;
    }

    /// <summary>Packs literal codes at widths derived from PDF table-entry counts.</summary>
    /// <param name="samples">The literal sequence.</param>
    /// <param name="earlyChange">The PDF EarlyChange setting.</param>
    /// <returns>The reference wire stream.</returns>
    private static byte[] WriteExpectedLiterals(byte[] samples, int earlyChange)
    {
        const int FirstWide = (1 << NineBits) - LzwCode.End;
        const int SecondWide = (1 << TenBits) - LzwCode.End;
        const int ThirdWide = (1 << ElevenBits) - LzwCode.End;
        var destination = new byte[PdfLzw.GetMaximumEncodedLength(samples.Length)];
        var writer = new MostSignificantBitWriter(destination);
        writer.Write(LzwCode.Clear, NineBits);
        for (var index = 0; index <= samples.Length; index++)
        {
            var width = (index + earlyChange) switch
            {
                < FirstWide => NineBits,
                < SecondWide => TenBits,
                < ThirdWide => ElevenBits,
                _ => LzwCode.MaximumWidth,
            };
            writer.Write(index == samples.Length ? (uint)LzwCode.End : samples[index], width);
        }

        return destination.AsSpan(0, writer.Complete()).ToArray();
    }

    /// <summary>Packs a short nine-bit sequence for a malformed-stream test.</summary>
    /// <param name="codes">The literal and control codes.</param>
    /// <returns>The encoded bytes.</returns>
    private static byte[] BuildCodes(params ReadOnlySpan<int> codes)
    {
        Span<byte> output = stackalloc byte[LzwCode.ByteBits];
        var writer = new MostSignificantBitWriter(output);
        foreach (var code in codes)
        {
            writer.Write((uint)code, NineBits);
        }

        return output[..writer.Complete()].ToArray();
    }

    /// <summary>Checks prediction and both LZW buffer sizing paths against the source bytes.</summary>
    /// <param name="samples">The generated image bytes.</param>
    /// <param name="options">The predictor options.</param>
    /// <param name="earlyChange">The PDF EarlyChange setting.</param>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>Whether the two-stage filter preserves the original bytes.</returns>
    private static bool RoundTrip(byte[] samples, PdfPredictorOptions options, int earlyChange, CancellationToken token)
    {
        var predicted = new byte[PdfPredictorRows.GetEncodedLength(samples.Length, options)];
        var size = PdfPredictorRows.Encode(samples, predicted, options, token);
        var encoded = new byte[PdfLzw.GetMaximumEncodedLength(size)];
        var written = PdfLzw.Encode(predicted, encoded, earlyChange, token);
        var writer = new ArrayBufferWriter<byte>();
        PdfLzw.EncodeTo(predicted, ref writer, earlyChange, token);
        var output = new byte[size];
        var expanded = PdfLzw.Decode(encoded.AsSpan(0, written), output, earlyChange, token);
        var growableOutput = new ReadableBuffer();
        var clean = PdfLzw.DecodeAvailable(writer.WrittenSpan, ref growableOutput, earlyChange, token);
        var original = PdfPredictorRows.Decode(output.AsSpan(0, expanded), options, token);
        return original == samples.Length && output.AsSpan(0, original).SequenceEqual(samples)
            && written == PdfLzw.GetEncodedLength(predicted, earlyChange, token) && writer.WrittenSpan.SequenceEqual(encoded.AsSpan(0, written))
            && clean && growableOutput.WrittenSpan.SequenceEqual(predicted);
    }

    /// <summary>Starts with a one-byte capacity so a string reference can trigger growth.</summary>
    private sealed class ReadableBuffer : ILzwDecodeBuffer
    {
        /// <summary>The backing writer.</summary>
        private readonly ArrayBufferWriter<byte> _writer = new(1);

        /// <inheritdoc/>
        public ReadOnlySpan<byte> WrittenSpan => _writer.WrittenSpan;

        /// <inheritdoc/>
        public void Advance(int count) => _writer.Advance(count);

        /// <inheritdoc/>
        public Memory<byte> GetMemory(int sizeHint) => _writer.GetMemory(sizeHint);

        /// <inheritdoc/>
        public Span<byte> GetSpan(int sizeHint) => _writer.GetSpan(sizeHint);
    }
}
