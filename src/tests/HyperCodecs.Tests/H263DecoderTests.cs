// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks baseline H.263 intra and predictive picture reconstruction.</summary>
public sealed partial class H263DecoderTests
{
    /// <summary>The luma width of a sub-QCIF picture.</summary>
    private const int Width = 128;

    /// <summary>The luma height of a sub-QCIF picture.</summary>
    private const int Height = 96;

    /// <summary>The number of macroblocks in the sub-QCIF picture.</summary>
    private const int Macroblocks = (Width / H263Format.MacroblockSide) * (Height / H263Format.MacroblockSide);

    /// <summary>The constant luma sample throughout the test picture.</summary>
    private const byte LumaSample = 37;

    /// <summary>The constant blue-difference sample throughout the test picture.</summary>
    private const byte BlueDifferenceSample = 89;

    /// <summary>The constant red-difference sample throughout the test picture.</summary>
    private const byte RedDifferenceSample = 171;

    /// <summary>Verifies that a skipped picture copies the private reference, not the exposed output.</summary>
    /// <returns>The reconstruction and reset checks.</returns>
    /// <exception cref="InvalidOperationException">The public factory did not select the H.263 decoder.</exception>
    [Test]
    public async Task Decode_SkippedPicture_PreservesPrivateReference()
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default);
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidOperationException("No baseline H.263 decoder.");
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(0);
        List<VideoFrame> output = [];
        decoder.Decode(CreatePacket(predictive: false), output);
        var first = output.Single();
        await Assert.That(HasExpectedSamples(first)).IsTrue();
        first.Y.AsSpan().Clear();
        decoder.Recycle(first);
        output.Clear();

        var predicted = CreatePacket(predictive: true);
        decoder.Decode(predicted, output);
        await Assert.That(HasExpectedSamples(output.Single())).IsTrue();

        decoder.Reset();
        output.Clear();
        await Assert.That(() => decoder.Decode(predicted, output)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that emitted pictures reopen, advance the picture clock, and can be sought independently.</summary>
    /// <param name="cancellationToken">Cancels writing the test pictures.</param>
    /// <returns>The elementary stream and pixel assertions.</returns>
    /// <exception cref="InvalidOperationException">The emitted file or its decoder could not be opened.</exception>
    [Test]
    public async Task EncodeIntra_ReopensAndSeeksToSecondPicture(CancellationToken cancellationToken)
    {
        const int Quantizer = 4;
        const double PicturePeriod = 1_001D / 30_000D;
        var frame = new VideoFrame(Width, Height, 0);
        frame.Y.AsSpan().Fill(LumaSample);
        frame.U.AsSpan().Fill(BlueDifferenceSample);
        frame.V.AsSpan().Fill(RedDifferenceSample);
        var file = new ArrayBufferWriter<byte>();
        H263IntraEncoder.Encode([frame, frame], Quantizer, file, cancellationToken);
        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException("The H.263 stream was not recognized.");
        using var decoder = VideoDecoders.Create(container.Tracks.Single()) ?? throw new InvalidOperationException("No baseline H.263 decoder.");
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        decoder.Decode(packet, output);
        await Assert.That(HasExpectedSamples(output.Single())).IsTrue();
        await Assert.That(output.Single().Time).IsEqualTo(0D);

        decoder.Reset();
        output.Clear();
        await Assert.That(container.Seek(container.Duration)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        decoder.Decode(packet, output);
        await Assert.That(HasExpectedSamples(output.Single())).IsTrue();
        await Assert.That(output.Single().Time).IsEqualTo(PicturePeriod);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks that seeking to a predicted packet rewinds to its preceding intra picture.</summary>
    /// <returns>The seek and packet flag assertions.</returns>
    /// <exception cref="InvalidOperationException">The elementary stream could not be opened.</exception>
    [Test]
    public async Task Seek_PredictedPicture_RewindsToIntraPicture()
    {
        var file = new ArrayBufferWriter<byte>();
        file.Write(CreatePacket(predictive: false).Data);
        file.Write(CreatePacket(predictive: true).Data);
        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException("The H.263 stream was not recognized.");

        var packet = new MediaPacket();
        await Assert.That(container.Seek(container.Duration)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0D);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsFalse();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Writes a baseline sub-QCIF packet with constant blocks or only skipped macroblocks.</summary>
    /// <param name="predictive">Whether to write the skipped prediction picture.</param>
    /// <returns>The complete test packet.</returns>
    private static MediaPacket CreatePacket(bool predictive)
    {
        const int PacketBytes = 512;
        const int ByteBits = 8;
        Span<byte> storage = stackalloc byte[PacketBytes];
        var writer = new MostSignificantBitWriter(storage);
        WriteHeader(ref writer, predictive);
        for (var block = 0; block < Macroblocks; block++)
        {
            writer.Write(1, 1);
            if (predictive)
            {
                continue;
            }

            const int LumaPatternBits = 4;
            const uint UncodedLumaPattern = 0b0011;
            writer.Write(UncodedLumaPattern, LumaPatternBits);
            writer.Write(LumaSample, ByteBits);
            writer.Write(LumaSample, ByteBits);
            writer.Write(LumaSample, ByteBits);
            writer.Write(LumaSample, ByteBits);
            writer.Write(BlueDifferenceSample, ByteBits);
            writer.Write(RedDifferenceSample, ByteBits);
        }

        const int IntraStuffingBits = 9;
        writer.Write(1, predictive ? IntraStuffingBits + 1 : IntraStuffingBits);
        var length = writer.Complete();
        var packet = new MediaPacket();
        storage[..length].CopyTo(packet.Begin(0, length, predictive ? 1 : 0, 1, !predictive));
        return packet;
    }

    /// <summary>Writes the fixed-format picture fields in H.263 section 5.1.</summary>
    /// <param name="writer">The packet bit writer.</param>
    /// <param name="predictive">Whether the macroblocks can refer to the preceding picture.</param>
    private static void WriteHeader(scoped ref MostSignificantBitWriter writer, bool predictive)
    {
        const int StartCodeBits = 22;
        const uint StartCode = 0x20;
        const int ByteBits = 8;
        const int TypeBits = 2;
        const uint TypeMarker = 0b10;
        const int FormatBits = 3;
        const int OptionsBits = 4;
        const int QuantizerBits = 5;
        writer.Write(StartCode, StartCodeBits);
        writer.Write(predictive ? 1U : 0U, ByteBits);
        writer.Write(TypeMarker, TypeBits);
        writer.Write(0, FormatBits);
        writer.Write(1, FormatBits);
        writer.Write(predictive ? 1U : 0U, 1);
        writer.Write(0, OptionsBits);
        writer.Write(1, QuantizerBits);
        writer.Write(0, 1);
        writer.Write(0, 1);
    }

    /// <summary>Checks all the samples of a reconstructed sub-QCIF picture.</summary>
    /// <param name="frame">The output picture.</param>
    /// <returns>Whether its dimensions and samples match the test packet.</returns>
    private static bool HasExpectedSamples(VideoFrame frame) =>
        frame is { Width: Width, Height: Height }
        && !frame.Y.AsSpan().ContainsAnyExcept(LumaSample)
        && !frame.U.AsSpan().ContainsAnyExcept(BlueDifferenceSample)
        && !frame.V.AsSpan().ContainsAnyExcept(RedDifferenceSample);
}
