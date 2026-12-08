// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks cropping, reference padding and geometry changes in H.263+.</summary>
public sealed class H263CustomPictureTests
{
    /// <summary>The visible size used for the padded-reference check.</summary>
    private const int VisibleSide = 20;

    /// <summary>The coded side of the padded reference.</summary>
    private const int CodedSide = 32;

    /// <summary>The quantizer used by the test encoder.</summary>
    private const int Quantizer = 3;

    /// <summary>The luma and chroma sample outside the bright part of the coded picture.</summary>
    private const byte DarkSample = 45;

    /// <summary>The luma and chroma sample found only in invisible padding.</summary>
    private const byte BrightSample = 93;

    /// <summary>Checks that an inter block can read decoded macroblocks beyond the visible crop.</summary>
    /// <param name="cancellationToken">Cancels encoding the reference.</param>
    /// <returns>The crop and motion compensation checks.</returns>
    /// <exception cref="InvalidOperationException">The stream or decoder could not be opened.</exception>
    [Test]
    public async Task Decode_CustomPicture_PreservesInvisibleReferenceSamples(CancellationToken cancellationToken)
    {
        const int LumaBlockSide = 8;
        const int ChromaBlockSide = LumaBlockSide >> 1;
        var file = new ArrayBufferWriter<byte>();
        var format = H263CustomFormat.ForEncoding(VisibleSide, VisibleSide, default, H263MotionMode.ExtendedLimited);
        WritePaddedReference(file, format, cancellationToken);
        WritePredictedCorner(file, format);

        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException("The padded H.263 stream did not open.");
        using var decoder = VideoDecoders.Create(container.Tracks.Single()) ?? throw new InvalidOperationException("The H.263 decoder was not selected.");
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        decoder.Decode(packet, output);
        await Assert.That(output[0].Width).IsEqualTo(VisibleSide);
        await Assert.That(output[0].Height).IsEqualTo(VisibleSide);
        await Assert.That(output[0].Y.AsSpan().Contains(BrightSample)).IsFalse();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        decoder.Decode(packet, output);
        await Assert.That(output[1].Y[(LumaBlockSide * VisibleSide) + LumaBlockSide]).IsEqualTo(BrightSample);
        var chromaOffset = (ChromaBlockSide * output[1].ChromaWidth) + ChromaBlockSide;
        var uncropped = ReadUncroppedReference(cancellationToken);
        const int UncroppedChromaCoordinate = 12;
        var source = (UncroppedChromaCoordinate * uncropped.ChromaWidth) + UncroppedChromaCoordinate;
        await Assert.That(output[1].U[chromaOffset]).IsEqualTo(uncropped.U[source]);
        await Assert.That(output[1].V[chromaOffset]).IsEqualTo(uncropped.V[source]);
    }

    /// <summary>Checks that an extended encoder can change visible size at an independent picture without resetting time.</summary>
    /// <param name="cancellationToken">Cancels writing the sequence.</param>
    /// <returns>The seek, timestamp, output size and aspect ratio checks.</returns>
    /// <exception cref="InvalidOperationException">The stream or decoder could not be opened.</exception>
    [Test]
    public async Task Encode_ForcedIntra_ChangesSizeAndKeepsClock(CancellationToken cancellationToken)
    {
        const int FirstWidth = 4;
        const int FirstHeight = 8;
        const int SecondHeight = 28;
        const double Period = 1_001D / 30_000D;
        const double LastTime = Period + Period;
        const int AspectWidth = 14;
        const int AspectHeight = 10;
        var encoder = new H263Encoder(FirstWidth, FirstHeight, Quantizer, H263MotionMode.ExtendedBounded, default, new(AspectWidth, AspectHeight));
        var first = CreateFlat(FirstWidth, FirstHeight);
        var second = CreateFlat(VisibleSide, SecondHeight);
        var file = new ArrayBufferWriter<byte>();
        await Assert.That(encoder.Encode(first, false, file, cancellationToken)).IsTrue();
        await Assert.That(() => encoder.Encode(second, false, file, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(encoder.Encode(second, true, file, cancellationToken)).IsTrue();
        await Assert.That(encoder.Encode(second, false, file, cancellationToken)).IsFalse();

        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException("The changing H.263 stream did not open.");
        var track = container.Tracks.Single();
        var aspect = new VideoSampleAspectRatio(AspectWidth >> 1, AspectHeight >> 1);
        await Assert.That(track.SampleAspectRatio).IsEqualTo(aspect);
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidOperationException("No decoder for the changing H.263 track.");
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        decoder.Decode(packet, output);
        await Assert.That(output[0].Width).IsEqualTo(FirstWidth);
        await Assert.That(output[0].Height).IsEqualTo(FirstHeight);
        await Assert.That(container.Seek(container.Duration)).IsTrue();
        decoder.Reset();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(Period);
        decoder.Decode(packet, output);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(LastTime);
        decoder.Decode(packet, output);
        await Assert.That(output[^1].Width).IsEqualTo(VisibleSide);
        await Assert.That(output[^1].Height).IsEqualTo(SecondHeight);
        await Assert.That(output[^1].SampleAspectRatio).IsEqualTo(aspect);
        await Assert.That(output[^1].Y.AsSpan().ContainsAnyExcept(DarkSample)).IsFalse();
    }

    /// <summary>Writes a reference with non-edge values in its invisible padding.</summary>
    /// <param name="file">The encoded output.</param>
    /// <param name="format">The visible picture format.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void WritePaddedReference(ArrayBufferWriter<byte> file, in H263SourceFormat format, CancellationToken cancellationToken)
    {
        const int BrightCorner = 24;
        var plane = CreateFlat(CodedSide, CodedSide);
        FillCorner(plane.Y, plane.Width, BrightCorner);
        FillCorner(plane.U, plane.ChromaWidth, BrightCorner >> 1);
        FillCorner(plane.V, plane.ChromaWidth, BrightCorner >> 1);
        var coding = new H263PictureCoding(new(H263MotionMode.ExtendedLimited, false), default, false);
        H263PictureWriter.Write(new(plane, null, null, format, default, Quantizer, coding), file, cancellationToken);
    }

    /// <summary>Decodes the same reference blocks without cropping to recover the quantized padding samples.</summary>
    /// <param name="cancellationToken">Cancels encoding the reference.</param>
    /// <returns>The entire reconstructed coded area.</returns>
    /// <exception cref="InvalidOperationException">The reference decoder could not be opened.</exception>
    private static VideoFrame ReadUncroppedReference(CancellationToken cancellationToken)
    {
        var bytes = new ArrayBufferWriter<byte>();
        var format = H263CustomFormat.ForEncoding(CodedSide, CodedSide, default, H263MotionMode.ExtendedLimited);
        WritePaddedReference(bytes, format, cancellationToken);
        var packet = new MediaPacket();
        bytes.WrittenSpan.CopyTo(packet.Begin(0, bytes.WrittenCount, 0, 1, true));
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, CodedSide, CodedSide, default);
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidOperationException("The uncropped H.263 decoder was not selected.");
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        return output.Single();
    }

    /// <summary>Moves the first macroblock down and right by one macroblock, leaving all other blocks unchanged.</summary>
    /// <param name="file">The encoded output.</param>
    /// <param name="format">The visible picture format.</param>
    private static void WritePredictedCorner(ArrayBufferWriter<byte> file, in H263SourceFormat format)
    {
        const int Capacity = 64;
        const int InterHeaderBits = 4;
        const uint InterWithoutResidual = 0b0111;
        const int DifferenceBits = 13;
        const uint PositiveThirtyTwo = 0x0554;
        var writer = new MostSignificantBitWriter(file.GetSpan(Capacity));
        var motion = new H263PictureMotion(H263MotionMode.ExtendedLimited, false);
        H263PictureHeader.Write(ref writer, format, new(1, default), Quantizer, predictive: true, motion);
        writer.Write(InterWithoutResidual, InterHeaderBits);
        writer.Write(PositiveThirtyTwo, DifferenceBits);
        writer.Write(PositiveThirtyTwo, DifferenceBits);
        var macroblocks = format.Geometry.Columns * format.Geometry.Rows;
        for (var index = 1; index < macroblocks; index++)
        {
            writer.Write(1, 1);
        }

        file.Advance(writer.Complete());
    }

    /// <summary>Creates a constant 4:2:0 picture.</summary>
    /// <param name="width">The luma width.</param>
    /// <param name="height">The luma height.</param>
    /// <returns>The constant picture.</returns>
    private static VideoFrame CreateFlat(int width, int height)
    {
        var frame = new VideoFrame(width, height, 0);
        frame.Y.AsSpan().Fill(DarkSample);
        frame.U.AsSpan().Fill(DarkSample);
        frame.V.AsSpan().Fill(DarkSample);
        return frame;
    }

    /// <summary>Fills the bottom-right transform block of a square plane.</summary>
    /// <param name="plane">The samples to fill.</param>
    /// <param name="stride">The width of the plane.</param>
    /// <param name="corner">The first bright column and row.</param>
    private static void FillCorner(byte[] plane, int stride, int corner)
    {
        for (var row = corner; row < stride; row++)
        {
            plane.AsSpan((row * stride) + corner, stride - corner).Fill(BrightSample);
        }
    }
}
