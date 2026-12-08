// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks SOF9 coefficient decoding, restart boundaries, and malformed arithmetic input.</summary>
public sealed class JpegArithmeticTests
{
    /// <summary>The side of one block.</summary>
    private const int Block = 8;

    /// <summary>The number of decisions packed into one reference byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The SOF9 precision byte's distance from the start of the marker.</summary>
    private const int PrecisionOffset = sizeof(uint);

    /// <summary>The height field offset in the SOF9 segment.</summary>
    private const int HeightOffset = PrecisionOffset + 1;

    /// <summary>The width field offset in the SOF9 segment.</summary>
    private const int WidthOffset = HeightOffset + sizeof(ushort);

    /// <summary>A quantisation step that makes the nonzero coefficients visible in RGBA8.</summary>
    private const byte QuantisationStep = 24;

    /// <summary>The sample value for a block with average=1 at quantisation step 24.</summary>
    private const byte RestartGray = 131;

    /// <summary>The sample value when all quantised coefficients are zero.</summary>
    private const byte NeutralGray = 128;

    /// <summary>The length of the synthetic stuffed entropy byte before EOI.</summary>
    private const int AdaptiveEntropyBytes = sizeof(ushort);

    /// <summary>The final probability state, index 110 with a most probable bit of one.</summary>
    private const byte FinalAdaptiveContext = 0xEE;

    /// <summary>The number of generated entropy sequences.</summary>
    private const int MutationCount = 64;

    /// <summary>The maximum number of compressed data bytes to generate.</summary>
    private const int MaximumPayload = 48;

    /// <summary>The reproducible CsCheck seed.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>Gets the SOI, square-pixel JFIF APP0 header, and DQT prefix for table zero.</summary>
    private static ReadOnlySpan<byte> Prefix =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10,
        0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x02, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00,
        0xFF, 0xDB, 0x00, 0x43, 0x00,
    ];

    /// <summary>Gets entropy bytes that decode to an average of 32768.</summary>
    private static ReadOnlySpan<byte> OversizedAverage => [0xD2, 0xF1, 0x40, 0x2D];

    /// <summary>Gets a chosen code byte FF, its stuffing byte, and EOI.</summary>
    private static ReadOnlySpan<byte> AdaptiveEntropy => [0xFF, 0x00, 0xFF, 0xD9];

    // Starting with A=0x10000 and Cx=0xFF00, use Table D.3 to split at A-Qe
    // and double A and Cx whenever A is below 0x8000. All further input bits are zero.
    /// <summary>Gets twenty-four independently traced decisions for one bin, packed most significant bit first.</summary>
    private static ReadOnlySpan<byte> AdaptiveDecisions => [0xA1, 0x03, 0x77];

    /// <summary>Checks the adaptive decisions, probability state and unread marker for the synthetic vector.</summary>
    /// <param name="cancellationToken">Cancels the reference comparison.</param>
    /// <returns>A task representing the comparison.</returns>
    [Test]
    public async Task Read_StuffedAdaptiveVector_MatchesDecisions(CancellationToken cancellationToken)
    {
        var result = CheckAdaptiveVector(cancellationToken);
        await Assert.That(result).IsEqualTo(AdaptiveEntropyBytes);
    }

    /// <summary>Checks the inverse transform of a grayscale block containing only its first detail coefficient.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the comparison.</returns>
    [Test]
    public async Task Decode_ArithmeticGrayDetail_MatchesSpatialSamples(CancellationToken cancellationToken)
    {
        var size = new ImageSize(JpegDiscreteCosineTransformOrder.Side, 1);

        // Table F.5 decisions: zero average, no EOB, nonzero k=1, positive, magnitude one, EOB.
        var source = MakeGray(size, [0x80]);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, actual, cancellationToken)).IsEqualTo(size);

        // 128 + 24/(4*sqrt(2)) * cos((2*x+1)*pi/16), rounded to the nearest sample.
        await Assert.That(MatchesGray(actual, [0x84, 0x84, 0x82, 0x81, 0x7F, 0x7E, 0x7C, 0x7C])).IsTrue();
    }

    /// <summary>Checks that all three component tables are decoded in interleaved scan order.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the comparison.</returns>
    [Test]
    public async Task Decode_ArithmeticInterleavedLumaChroma_ProducesOpaqueNeutralGray(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        var output = new ArrayBufferWriter<byte>();
        WriteFramePrefix(output);
        WriteFrame(output, size, color: true);

        // Three pairs of zero average and EOB, on three independent probability-table destinations.
        ReadOnlySpan<byte> scan = [0xFF, 0xDA, 0x00, 0x0C, 0x03, 0x01, 0x00, 0x02, 0x11, 0x03, 0x22, 0x00, 0x3F, 0x00, 0x3C, 0xFF, 0xD9];
        output.Write(scan);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(output.WrittenMemory, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(MatchesGray(actual, [NeutralGray])).IsTrue();
    }

    /// <summary>Checks that restarting clears both the average predictor and adaptive bins.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the comparison.</returns>
    [Test]
    public async Task Decode_ArithmeticRestart_ResetsPredictorAndProbabilities(CancellationToken cancellationToken)
    {
        const int Width = 17;
        var size = new ImageSize(Width, 1);

        // Each interval codes average +1 followed by EOB. The reduced codeword 0xB4 is valid for each interval.
        var source = MakeGray(size, [0xB4, 0xFF, 0xD0, 0xB4, 0xFF, 0xD1, 0xB4], restart: true);
        var expected = new byte[Width];
        expected.AsSpan().Fill(RestartGray);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(MatchesGray(actual, expected)).IsTrue();
    }

    /// <summary>Checks that a wrong arithmetic restart marker is rejected.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task Decode_ArithmeticRestartOutOfSequence_RejectsFrame(CancellationToken cancellationToken)
    {
        var size = new ImageSize(JpegDiscreteCosineTransformOrder.Side + 1, 1);
        var source = MakeGray(size, [0xB4, 0xFF, 0xD1, 0xB4], restart: true);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an average whose difference carries it past the signed sixteen-bit range.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    public async Task Decode_ArithmeticAverageBeyondRange_RejectsFrame(CancellationToken cancellationToken)
    {
        // The decisions are a positive difference with a fourteen-bit leading bit and a suffix of ones, which sum to 32768.
        var size = new ImageSize(Block, Block);
        var source = MakeGray(size, OversizedAverage);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("DC coefficient");
    }

    /// <summary>Checks that arbitrary bounded arithmetic data either decodes or rejects as invalid.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_ArbitraryArithmeticEntropy_KeepsOutputBounded(CancellationToken cancellationToken) =>
        Gen.Byte.Array[0, MaximumPayload].Sample(input => CheckFuzz(input, cancellationToken), seed: Seed, iter: MutationCount, threads: 1);

    /// <summary>Compares the decisions and final context before reporting the marker position.</summary>
    /// <param name="cancellationToken">Cancels the reference comparison.</param>
    /// <returns>The marker offset, or -1 if the decisions or final context differ.</returns>
    private static int CheckAdaptiveVector(CancellationToken cancellationToken)
    {
        var reader = new JpegArithmeticReader(AdaptiveEntropy);
        byte context = 0;
        foreach (var value in AdaptiveDecisions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var index = ByteBits - 1; index >= 0; index--)
            {
                if (reader.Read(ref context) != ((value >> index) & 1))
                {
                    return -1;
                }
            }
        }

        reader.Finish(cancellationToken);
        return context == FinalAdaptiveContext ? reader.Consumed : -1;
    }

    /// <summary>Builds a single-component SOF9 image with the requested entropy segment.</summary>
    /// <param name="size">The synthetic frame dimensions.</param>
    /// <param name="entropy">The bytes following SOS and preceding EOI.</param>
    /// <returns>The encoded grayscale image.</returns>
    private static byte[] MakeGray(ImageSize size, ReadOnlySpan<byte> entropy) => MakeGray(size, entropy, restart: false);

    /// <summary>Builds a single-component SOF9 image with optional restarts after one unit.</summary>
    /// <param name="size">The synthetic frame dimensions.</param>
    /// <param name="entropy">The already-stuffed entropy and restart markers.</param>
    /// <param name="restart">Whether to require a restart after each minimum coded unit.</param>
    /// <returns>The encoded grayscale image.</returns>
    private static byte[] MakeGray(ImageSize size, ReadOnlySpan<byte> entropy, bool restart)
    {
        var output = new ArrayBufferWriter<byte>();
        WriteFramePrefix(output);
        WriteFrame(output, size, color: false);
        if (restart)
        {
            // Define interval one, average range L=U=2 and detail pivot seven.
            ReadOnlySpan<byte> conditioning = [0xFF, 0xDD, 0x00, 0x04, 0x00, 0x01, 0xFF, 0xCC, 0x00, 0x06, 0x00, 0x22, 0x10, 0x07];
            output.Write(conditioning);
        }

        ReadOnlySpan<byte> scanHeader = [0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00];
        ReadOnlySpan<byte> end = [0xFF, 0xD9];
        output.Write(scanHeader);
        output.Write(entropy);
        output.Write(end);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes JFIF and the single, constant quantisation table.</summary>
    /// <param name="output">The new synthetic JPEG destination.</param>
    private static void WriteFramePrefix(ArrayBufferWriter<byte> output)
    {
        output.Write(Prefix);
        output.GetSpan(JpegDiscreteCosineTransformOrder.Coefficients)[..JpegDiscreteCosineTransformOrder.Coefficients].Fill(QuantisationStep);
        output.Advance(JpegDiscreteCosineTransformOrder.Coefficients);
    }

    /// <summary>Writes a grayscale or three-component SOF9 frame marker.</summary>
    /// <param name="output">The JPEG writer after DQT.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="color">Whether to use interleaved Y, Cb and Cr components.</param>
    private static void WriteFrame(IBufferWriter<byte> output, ImageSize size, bool color)
    {
        Span<byte> frame = color
            ? [0xFF, 0xC9, 0x00, 0x11, 0x08, 0x00, 0x00, 0x00, 0x00, 0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x00, 0x03, 0x11, 0x00]
            : [0xFF, 0xC9, 0x00, 0x0B, 0x08, 0x00, 0x00, 0x00, 0x00, 0x01, 0x01, 0x11, 0x00];
        BinaryPrimitives.WriteUInt16BigEndian(frame[HeightOffset..], (ushort)size.Height);
        BinaryPrimitives.WriteUInt16BigEndian(frame[WidthOffset..], (ushort)size.Width);
        output.Write(frame);
    }

    /// <summary>Checks RGB channels against the supplied gray value and requires opaque alpha.</summary>
    /// <param name="actual">The decoded RGBA8 values.</param>
    /// <param name="expected">The expected grayscale levels in pixel order.</param>
    /// <returns>Whether every channel has the expected value.</returns>
    private static bool MatchesGray(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> expected)
    {
        for (var index = 0; index < expected.Length; index++)
        {
            var next = actual.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            if (next[^1] != byte.MaxValue || next[..^1].ContainsAnyExcept(expected[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Wraps arbitrary stuffed entropy in a small frame and checks its output guard bytes.</summary>
    /// <param name="input">The generated arithmetic bytes before stuffing.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the image is valid or rejected without writing outside its destination.</returns>
    private static bool CheckFuzz(ReadOnlySpan<byte> input, CancellationToken cancellationToken)
    {
        var entropy = new ArrayBufferWriter<byte>();
        foreach (var value in input)
        {
            var target = entropy.GetSpan(sizeof(ushort));
            target[0] = value;
            target[1] = 0;
            entropy.Advance(value == byte.MaxValue ? sizeof(ushort) : 1);
        }

        var size = new ImageSize(JpegDiscreteCosineTransformOrder.Side, JpegDiscreteCosineTransformOrder.Side);
        var source = MakeGray(size, entropy.WrittenSpan);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = byte.MaxValue;
        try
        {
            if (ImageDecoders.Decode(source, output.AsSpan(0, size.RedGreenBlueAlphaByteCount), cancellationToken) != size)
            {
                return false;
            }
        }
        catch (InvalidDataException)
        {
            // Entropy mutations can invalidate coefficient ranges, but cannot resize the destination.
        }

        return output[^1] == byte.MaxValue;
    }
}
