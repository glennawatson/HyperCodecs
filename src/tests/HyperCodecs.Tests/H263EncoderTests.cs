// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.Intrinsics;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks the independent pictures, residuals and reference lifetime of the baseline encoder.</summary>
public sealed partial class H263EncoderTests
{
    /// <summary>The sub-QCIF width.</summary>
    private const int Width = 128;

    /// <summary>The sub-QCIF height.</summary>
    private const int Height = 96;

    /// <summary>The fixed H.263 quantizer used to write test pictures.</summary>
    private const int Quantizer = 3;

    /// <summary>The original luma value.</summary>
    private const byte OriginalSample = 40;

    /// <summary>The changed luma value in the predicted picture.</summary>
    private const byte ChangedSample = 94;

    /// <summary>The changed chroma value below the original value.</summary>
    private const byte LowerChromaSample = 18;

    /// <summary>Checks that skips and signed luma and chroma residuals survive container reads.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The encoding and reconstruction checks.</returns>
    /// <exception cref="InvalidOperationException">The file or decoder could not be opened.</exception>
    [Test]
    public async Task Encode_PredictedPictures_ReconstructsSkipsAndResiduals(CancellationToken cancellationToken)
    {
        const int PictureCount = 3;
        var encoder = new H263Encoder(Width, Height, Quantizer);
        var file = new ArrayBufferWriter<byte>();
        var frame = CreateFlat(OriginalSample);
        await Assert.That(encoder.Encode(frame, forceIntraPicture: false, file, cancellationToken)).IsTrue();

        await Assert.That(encoder.Encode(frame, forceIntraPicture: false, file, cancellationToken)).IsFalse();
        frame.Y.AsSpan().Fill(ChangedSample);
        frame.U.AsSpan().Fill(LowerChromaSample);
        frame.V.AsSpan().Fill(ChangedSample);
        await Assert.That(encoder.Encode(frame, forceIntraPicture: false, file, cancellationToken)).IsFalse();

        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException("The H.263 file was not recognized.");
        using var decoder = VideoDecoders.Create(container.Tracks.Single()) ?? throw new InvalidOperationException("The H.263 decoder was not created.");
        var packet = new MediaPacket();
        List<VideoFrame> frames = [];
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        var independentLength = packet.Length;
        decoder.Decode(packet, frames);

        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsFalse();
        await Assert.That(packet.Length).IsLessThan(independentLength);
        decoder.Decode(packet, frames);

        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsFalse();
        decoder.Decode(packet, frames);
        await Assert.That(frames.Count).IsEqualTo(PictureCount);
        await Assert.That(frames[0].Y.AsSpan().SequenceEqual(frames[1].Y)).IsTrue();
        await Assert.That(IsNear(frames[2].Y, ChangedSample)).IsTrue();
        await Assert.That(IsNear(frames[2].U, LowerChromaSample)).IsTrue();
        await Assert.That(IsNear(frames[2].V, ChangedSample)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks that failed output does not commit a new reference and that reset restarts the sequence.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The reference and clock checks.</returns>
    [Test]
    public async Task Encode_FailedDestination_KeepsReferenceAndClock(CancellationToken cancellationToken)
    {
        var encoder = new H263Encoder(Width, Height, Quantizer);
        var original = CreateFlat(OriginalSample);
        var changed = CreateFlat(ChangedSample);
        var file = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(original, forceIntraPicture: false, file, cancellationToken);
        var firstPicture = file.WrittenSpan.ToArray();

        var rejecting = new RejectingWriter();
        await Assert.That(() => encoder.Encode(changed, forceIntraPicture: false, rejecting, cancellationToken)).Throws<IOException>();
        file.ResetWrittenCount();
        await Assert.That(encoder.Encode(original, forceIntraPicture: false, file, cancellationToken)).IsFalse();

        var control = new H263Encoder(Width, Height, Quantizer);
        var expected = new ArrayBufferWriter<byte>();
        _ = control.Encode(original, forceIntraPicture: false, expected, cancellationToken);
        expected.ResetWrittenCount();
        _ = control.Encode(original, forceIntraPicture: false, expected, cancellationToken);
        await Assert.That(file.WrittenSpan.SequenceEqual(expected.WrittenSpan)).IsTrue();

        encoder.Reset();
        file.ResetWrittenCount();
        await Assert.That(encoder.Encode(original, forceIntraPicture: false, file, cancellationToken)).IsTrue();
        await Assert.That(file.WrittenSpan.SequenceEqual(firstPicture)).IsTrue();
    }

    /// <summary>Checks that a forced intra picture at clock rollover can be sought without returning to clock zero.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The seek and wrapped-clock checks.</returns>
    /// <exception cref="InvalidOperationException">The file could not be opened.</exception>
    [Test]
    public async Task Encode_ClockWrap_IndexesForcedIntraPicture(CancellationToken cancellationToken)
    {
        const int RolloverPicture = byte.MaxValue + 1;
        const double PicturePeriod = 1_001D / 30_000D;
        var encoder = new H263Encoder(Width, Height, Quantizer);
        var frame = CreateFlat(OriginalSample);
        var file = new ArrayBufferWriter<byte>();
        for (var index = 0; index <= RolloverPicture; index++)
        {
            _ = encoder.Encode(frame, forceIntraPicture: index == RolloverPicture, file, cancellationToken);
        }

        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException("The H.263 file was not recognized.");

        var packet = new MediaPacket();
        await Assert.That(container.Seek(container.Duration)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(RolloverPicture * PicturePeriod);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks whole-pixel, horizontal, vertical and diagonal prediction against scalar rounding and scoring.</summary>
    /// <param name="halfColumn">One when the prediction uses the next column.</param>
    /// <param name="halfRow">One when the prediction uses the next row.</param>
    /// <param name="roundsDown">Whether the prediction rounds down.</param>
    /// <returns>The interpolation and score checks.</returns>
    [Test]
    [Arguments(0, 0, false)]
    [Arguments(1, 0, false)]
    [Arguments(0, 1, false)]
    [Arguments(1, 1, false)]
    [Arguments(0, 0, true)]
    [Arguments(1, 0, true)]
    [Arguments(0, 1, true)]
    [Arguments(1, 1, true)]
    public async Task MotionRows_MatchScalarPredictionAndScore(int halfColumn, int halfRow, bool roundsDown)
    {
        const int Samples = H263Format.MacroblockSide;
        const int Stride = Samples + 1;
        const int Seed = 71;
        var reference = new byte[Stride + Stride];
        var source = new byte[Samples];
        var random = new SeededRandom(Seed);
        random.NextBytes(reference);
        random.NextBytes(source);

        // Put the last predicted pixel at the end of the available contributing row.
        var offset = 1 - halfColumn;
        var lower = halfRow * Stride;
        var predicted = H263MotionRows.Predict(reference, offset, halfColumn, lower, roundsDown);
        var expectedError = 0;
        Span<byte> expected = stackalloc byte[Samples];
        Span<byte> actual = stackalloc byte[Samples];
        predicted.CopyTo(actual);
        for (var index = 0; index < Samples; index++)
        {
            expected[index] = H263Motion.Interpolate(reference, offset + index, halfColumn, lower, roundsDown);
            expectedError += Math.Abs(source[index] - expected[index]);
        }

        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
        await Assert.That(H263MotionRows.AbsoluteError(source, predicted)).IsEqualTo(expectedError);
    }

    /// <summary>Builds a flat eight-bit source picture.</summary>
    /// <param name="sample">The value to use in each plane.</param>
    /// <returns>The source picture.</returns>
    private static VideoFrame CreateFlat(byte sample)
    {
        var frame = new VideoFrame(Width, Height, 0);
        frame.Y.AsSpan().Fill(sample);
        frame.U.AsSpan().Fill(sample);
        frame.V.AsSpan().Fill(sample);
        return frame;
    }

    /// <summary>Checks the quantized prediction error against a flat source plane.</summary>
    /// <param name="plane">The reconstructed plane.</param>
    /// <param name="expected">The source sample.</param>
    /// <returns>Whether every sample is within one level of the source.</returns>
    private static bool IsNear(ReadOnlySpan<byte> plane, byte expected) => !plane.ContainsAnyExceptInRange((byte)(expected - 1), (byte)(expected + 1));

    /// <summary>A destination that cannot accept the picture bytes.</summary>
    private sealed class RejectingWriter : IBufferWriter<byte>
    {
        /// <summary>The error returned by this writer.</summary>
        private const string RejectedOutput = "Output was rejected.";

        /// <inheritdoc/>
        public void Advance(int count) => throw new IOException(RejectedOutput);

        /// <inheritdoc/>
        public Memory<byte> GetMemory(int sizeHint) => throw new IOException(RejectedOutput);

        /// <inheritdoc/>
        public Span<byte> GetSpan(int sizeHint) => throw new IOException(RejectedOutput);
    }
}
