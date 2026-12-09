// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks the ProRes wire format and reconstructs generated ten-bit frames independently.</summary>
public sealed class ProResEncoderTests
{
    /// <summary>The ten-bit sample representing neutral chroma or half-range luma.</summary>
    private const ushort Midpoint = 512;

    /// <summary>The number of distinct ten-bit sample values.</summary>
    private const int SampleValues = 1_024;

    /// <summary>Checks all the header fields and DC-only entropy streams against SMPTE RDD 36.</summary>
    /// <param name="cancellationToken">Cancels frame encoding or verification.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_NeutralSinglePixel_WritesExactV0Frame(CancellationToken cancellationToken)
    {
        // One visible sample extends to four luma and two blocks per chroma plane.
        // Section 7.1.1.3: QDC=0 writes "100000 1000 1 1" for Y, "100000 1000" for Cb and Cr.
        const string Expected = "000000326963706600140000687970630001000180100101010000004000000016000130000C300100020002823082008200";
        var output = new ArrayBufferWriter<byte>();
        ProResEncoder.Encode([Midpoint], [Midpoint], [Midpoint], new(1, 1, 1), output, cancellationToken);

        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks a row made up of all the slice widths from SMPTE RDD 36 §6.2.</summary>
    /// <param name="cancellationToken">Cancels frame encoding or verification.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_FifteenMacroblockColumns_WritesEightFourTwoAndOne(CancellationToken cancellationToken)
    {
        const int Width = 237;
        const int Height = 17;
        const int TableCountOffset = 33;
        const ushort SliceCount = 8;
        const int TableOffset = 36;

        // Two macroblock rows. For all-zero DC coefficients, Y needs 40, 24, 16 and 12 bits,
        // while each chroma stream needs 24, 16, 12 and 10 bits for the four slice widths.
        const string SliceSizes = "0011000D000C000C0011000D000C000C";
        var frame = new ProResEncodingOptions(Width, Height, 1);
        var luma = new ushort[Width * Height];
        var chroma = new ushort[((Width + 1) >> 1) * Height];
        luma.AsSpan().Fill(Midpoint);
        chroma.AsSpan().Fill(Midpoint);
        var output = new ArrayBufferWriter<byte>();
        ProResEncoder.Encode(luma, chroma, chroma, frame, output, cancellationToken);

        var actualCount = BinaryPrimitives.ReadUInt16BigEndian(output.WrittenSpan[TableCountOffset..]);
        var actualTable = Convert.ToHexString(output.WrittenSpan.Slice(TableOffset, SliceCount * sizeof(ushort)));
        await Assert.That(actualCount).IsEqualTo(SliceCount);
        await Assert.That(actualTable).IsEqualTo(SliceSizes);
    }

    /// <summary>Fuzzes dimensions and sample content, reconstructing each plane from the encoded bitstream.</summary>
    /// <param name="cancellationToken">Cancels sampling and operations on each frame.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedPlanes_ReconstructsAllThreeWithinFive(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 33;
        const int MaximumHeight = 21;
        const int Samples = 48;
        const string Seed = "0N0XIzNsQ0O2";
        var frames = Gen.Select(
            Gen.Int[1, MaximumWidth],
            Gen.Int[1, MaximumHeight],
            Gen.Int[0, int.MaxValue],
            static (width, height, seed) => new ProResTestCase(width, height, seed));
        await frames.SampleAsync(frame => AssertRoundtripAsync(frame, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Checks the upper quantization scale from SMPTE RDD 36 Table 15.</summary>
    /// <param name="cancellationToken">Cancels encoding or verification.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_UpperQuantizationIndex_ReconstructsConstantPlanes(CancellationToken cancellationToken)
    {
        const int QuantizationIndex = 144;
        const ushort Luma = 608;
        const ushort ChromaBlue = 416;
        const ushort ChromaRed = 704;
        var output = new ArrayBufferWriter<byte>();
        ProResEncoder.Encode([Luma], [ChromaBlue], [ChromaRed], new(1, 1, QuantizationIndex), output, cancellationToken);
        var decoded = ProResTestFrameReader.Read(output.WrittenSpan, cancellationToken);

        await Assert.That(decoded.Luma[0]).IsEqualTo(Luma);
        await Assert.That(decoded.ChromaBlue[0]).IsEqualTo(ChromaBlue);
        await Assert.That(decoded.ChromaRed[0]).IsEqualTo(ChromaRed);
    }

    /// <summary>Checks invalid quantization, dimensions, counts and sample values before publication.</summary>
    /// <param name="cancellationToken">Cancels failed encoding attempts.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_InvalidInput_LeavesDestinationUnchanged(CancellationToken cancellationToken)
    {
        const int InvalidIndex = 225;
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ProResEncoder.Encode([Midpoint], [Midpoint], [Midpoint], new(1, 1, InvalidIndex), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ProResEncoder.Encode([Midpoint], [Midpoint], [Midpoint], new(0, 1, 1), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ProResEncoder.Encode([Midpoint], [], [Midpoint], new(1, 1, 1), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ProResEncoder.Encode([Midpoint], [Midpoint], [SampleValues], new(1, 1, 1), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks cancellation before any writes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesDestinationUnchanged()
    {
        var token = new CancellationToken(canceled: true);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ProResEncoder.Encode([Midpoint], [Midpoint], [Midpoint], new(1, 1, 1), output, token))
            .Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that all planes reconstruct within the expected quantization error.</summary>
    /// <param name="frame">The generated dimensions and seed.</param>
    /// <param name="cancellationToken">Cancels encoding and verification.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundtripAsync(ProResTestCase frame, CancellationToken cancellationToken)
    {
        const int ErrorLimit = 5;
        var random = new SeededRandom(frame.Seed);
        var chromaWidth = (frame.Width + 1) >> 1;
        var luma = GeneratePlane(frame.Width * frame.Height, random);
        var chromaBlue = GeneratePlane(chromaWidth * frame.Height, random);
        var chromaRed = GeneratePlane(chromaBlue.Length, random);
        var output = new ArrayBufferWriter<byte>();
        var options = new ProResEncodingOptions(frame.Width, frame.Height, 1);
        ProResEncoder.Encode(luma, chromaBlue, chromaRed, options, output, cancellationToken);
        var decoded = ProResTestFrameReader.Read(output.WrittenSpan, cancellationToken);
        await Assert.That(decoded.Width).IsEqualTo(frame.Width);
        await Assert.That(decoded.Height).IsEqualTo(frame.Height);
        await Assert.That(MaximumError(luma, decoded.Luma)).IsLessThanOrEqualTo(ErrorLimit);
        await Assert.That(MaximumError(chromaBlue, decoded.ChromaBlue)).IsLessThanOrEqualTo(ErrorLimit);
        await Assert.That(MaximumError(chromaRed, decoded.ChromaRed)).IsLessThanOrEqualTo(ErrorLimit);
    }

    /// <summary>Produces a reproducible plane with both smooth and detailed values.</summary>
    /// <param name="length">The number of samples.</param>
    /// <param name="random">The source of deterministic variations.</param>
    /// <returns>The generated ten-bit samples.</returns>
    private static ushort[] GeneratePlane(int length, SeededRandom random)
    {
        var output = new ushort[length];
        for (var index = 0; index < length; index++)
        {
            output[index] = (ushort)random.Next(SampleValues);
        }

        return output;
    }

    /// <summary>Measures the largest absolute pixel difference in a plane.</summary>
    /// <param name="expected">The original samples.</param>
    /// <param name="actual">The reconstructed samples.</param>
    /// <returns>The worst absolute difference.</returns>
    private static int MaximumError(ReadOnlySpan<ushort> expected, ReadOnlySpan<ushort> actual)
    {
        var maximum = 0;
        for (var index = 0; index < expected.Length; index++)
        {
            maximum = Math.Max(maximum, Math.Abs(expected[index] - actual[index]));
        }

        return maximum;
    }

    /// <summary>Generated frame dimensions and sample selection seed.</summary>
    /// <param name="Width">The luma width.</param>
    /// <param name="Height">The frame height.</param>
    /// <param name="Seed">The deterministic sample seed.</param>
    private sealed record ProResTestCase(int Width, int Height, int Seed);
}
