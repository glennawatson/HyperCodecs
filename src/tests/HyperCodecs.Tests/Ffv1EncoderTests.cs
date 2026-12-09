// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Checks FFV1 packet framing, lossless prediction, cancellation and bounded generated images.</summary>
public sealed class Ffv1EncoderTests
{
    /// <summary>The number of deterministic image cases checked by CsCheck.</summary>
    private const int FuzzCases = 96;

    /// <summary>The reproducible CsCheck test seed.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>The maximum edge length in generated small images.</summary>
    private const int FuzzEdge = 35;

    /// <summary>The number of equally sized planes in a YCbCr444 frame.</summary>
    private const int ColorPlanes = 3;

    /// <summary>Checks the CRC orientation, initialization and finalization against an independent check value.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parity_StandardCheckValue_IsUnreflectedAndUncomplemented(CancellationToken cancellationToken)
    {
        const uint Expected = 0x89A1897F;
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(Ffv1Parity.Append("123456789"u8, 0)).IsEqualTo(Expected);
    }

    /// <summary>Checks modulo residuals and state resets across an odd frame's four independent slices.</summary>
    /// <param name="cancellationToken">Cancels the test and codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OddColorFrame_PreservesAllSamplesAcrossFourSlices(CancellationToken cancellationToken)
    {
        const int Width = 353;
        const int Height = 289;
        const int GridSide = 2;
        const int Seed = 0x465631;
        var format = new Ffv1Format(Width, Height, Ffv1PixelFormat.LumaChroma444);
        var samples = new byte[Width * Height * ColorPlanes];
        new SeededRandom(Seed).NextBytes(samples);

        var result = RoundTrip(format, samples, cancellationToken);
        await Assert.That(result.Grid.Columns).IsEqualTo(GridSide);
        await Assert.That(result.Grid.Rows).IsEqualTo(GridSide);
        await Assert.That(result.Samples.AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Checks generated grayscale and full-resolution color data against the RFC range-decoder model.</summary>
    /// <param name="chroma">Whether the case includes Cb and Cr.</param>
    /// <param name="cancellationToken">Cancels the test and codec.</param>
    /// <returns>A task representing the asynchronous property.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task Encode_GeneratedPlanes_DecodeWithoutLoss(bool chroma, CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, FuzzEdge], Gen.Int[1, FuzzEdge], (width, height) =>
                new Ffv1Format(width, height, chroma ? Ffv1PixelFormat.LumaChroma444 : Ffv1PixelFormat.Gray8))
            .SelectMany(format =>
                Gen.Byte.Array[format.Width * format.Height * (chroma ? ColorPlanes : 1)]
                    .Select(samples => new TestFrame(format, samples)))
            .SampleAsync(frame => AssertRoundTripAsync(frame, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Checks scalar and hardware median prediction at the left edge and after a vector tail.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Subtract_UnalignedRows_MatchesScalarForEverySample(CancellationToken cancellationToken)
    {
        const int Width = 37;
        const int Seed = 0xFF01;
        var random = new SeededRandom(Seed);
        var above = new byte[Width];
        var current = new byte[Width];
        var scalar = new byte[Width];
        var accelerated = new byte[Width];
        random.NextBytes(above);
        random.NextBytes(current);
        cancellationToken.ThrowIfCancellationRequested();
        Ffv1Prediction.Subtract(current, above, scalar, vectorize: false);
        Ffv1Prediction.Subtract(current, above, accelerated, vectorize: Vector128.IsHardwareAccelerated);
        await Assert.That(accelerated.AsSpan().SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Verifies that a wrong plane length is rejected before any frame bytes are appended.</summary>
    /// <param name="cancellationToken">Cancels the test and codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_WrongPlaneLength_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        var color = new Ffv1Format(1, 1, Ffv1PixelFormat.LumaChroma444);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Ffv1Encoder.Encode(color, [0x10], [], [0x80], writer, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Verifies that a cancelled writer call leaves existing output untouched.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var gray = new Ffv1Format(1, 1, Ffv1PixelFormat.Gray8);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Ffv1Encoder.Encode(gray, [0x80], writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Decodes the written bytes and compares every sample with the generated input.</summary>
    /// <param name="frame">The generated test fixture.</param>
    /// <param name="cancellationToken">Cancels the codec and property.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(TestFrame frame, CancellationToken cancellationToken)
    {
        var result = RoundTrip(frame.Format, frame.Samples, cancellationToken);
        await Assert.That(result.Samples.AsSpan().SequenceEqual(frame.Samples)).IsTrue();
    }

    /// <summary>Writes a configuration and frame, then reads each as a distinct block.</summary>
    /// <param name="format">The frame geometry and color format.</param>
    /// <param name="samples">Consecutive source planes in wire order.</param>
    /// <param name="cancellationToken">Cancels the round trip.</param>
    /// <returns>The parsed geometry and decoded samples.</returns>
    private static DecodedFrame RoundTrip(Ffv1Format format, byte[] samples, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        Ffv1Encoder.WriteConfiguration(format, writer, cancellationToken);
        var grid = Ffv1PacketTestReader.ReadGrid(writer.WrittenSpan, format);
        writer.ResetWrittenCount();
        if (format.PixelFormat == Ffv1PixelFormat.Gray8)
        {
            Ffv1Encoder.Encode(format, samples, writer, cancellationToken);
        }
        else
        {
            var area = format.Width * format.Height;
            Ffv1Encoder.Encode(format, samples.AsSpan(0, area), samples.AsSpan(area, area), samples.AsSpan(^area), writer, cancellationToken);
        }

        var decoded = new byte[samples.Length];
        Ffv1PacketTestReader.ReadPacket(writer.WrittenSpan, format, grid, decoded, cancellationToken);
        return new(grid, decoded);
    }

    /// <summary>Describes a generated input and its expected format.</summary>
    /// <param name="Format">The encoder's dimensions and plane layout.</param>
    /// <param name="Samples">The source planes in order.</param>
    private sealed record TestFrame(Ffv1Format Format, byte[] Samples);

    /// <summary>Collects the dimensions and samples reconstructed from an encoded frame.</summary>
    /// <param name="Grid">The independent slice layout parsed from the Configuration Record.</param>
    /// <param name="Samples">The decoded planes in order.</param>
    private sealed record DecodedFrame(Ffv1SliceGrid Grid, byte[] Samples);
}
