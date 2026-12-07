// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Mp4;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex K slice ordering, positioning and coverage.</summary>
public sealed class H263SliceTests
{
    /// <summary>The visible side of a three-by-three macroblock picture.</summary>
    private const int PictureSide = 48;

    /// <summary>The final macroblock in a three-by-three macroblock picture.</summary>
    private const int LastAddress = 8;

    /// <summary>The starting quantizer used by the test pictures.</summary>
    private const int Quantizer = 1;

    /// <summary>The maximum macroblocks per written slice.</summary>
    private const int SliceLimit = 4;

    /// <summary>Checks that all four Annex K submodes preserve macroblock placement and skip-picture reconstruction.</summary>
    /// <param name="sliceColumns">The rectangular width, or zero for free-running slices.</param>
    /// <param name="reverseOrder">Whether slice addresses are sent in descending order.</param>
    /// <param name="expectedFirst">The expected first macroblock address.</param>
    /// <param name="cancellationToken">Cancels writing or reading the example packets.</param>
    /// <returns>The wire and decoded picture checks.</returns>
    [Test]
    [Arguments(0, false, 0)]
    [Arguments(0, true, LastAddress)]
    [Arguments(2, false, 0)]
    [Arguments(2, true, LastAddress)]
    public async Task Encode_SliceSubmodes_PreserveMacroblockPositions(int sliceColumns, bool reverseOrder, int expectedFirst, CancellationToken cancellationToken)
    {
        var slices = new H263SliceOptions(SliceLimit, sliceColumns, reverseOrder);
        var options = new H263EncoderOptions(H263MotionMode.ExtendedBounded, default, default, true, H263IntraPrediction.FromAbove) { Slices = slices };
        var encoder = H263Encoder.Create(PictureSide, PictureSide, Quantizer, options);
        var picture = MakePicture();
        var encoded = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(picture, false, encoded, cancellationToken);
        var first = ReadFirstAddress(encoded.WrittenSpan, cancellationToken);
        using var decoder = CreateDecoder(PictureSide, PictureSide);
        var reconstructed = Decode(decoder, encoded.WrittenSpan, cancellationToken);
        encoded.ResetWrittenCount();
        var isKey = encoder.Encode(picture, false, encoded, cancellationToken);
        var predicted = Decode(decoder, encoded.WrittenSpan, cancellationToken);
        await Assert.That(first).IsEqualTo(expectedFirst);
        await Assert.That(reconstructed.Y.AsSpan().SequenceEqual(picture.Y)).IsTrue();
        await Assert.That(predicted.Y.AsSpan().SequenceEqual(picture.Y)).IsTrue();
        await Assert.That(predicted.U.AsSpan().SequenceEqual(picture.U)).IsTrue();
        await Assert.That(predicted.V.AsSpan().SequenceEqual(picture.V)).IsTrue();
        await Assert.That(isKey).IsFalse();
    }

    /// <summary>Rejects overlapping slices and slices that end partway through a rectangular row.</summary>
    /// <param name="firstSliceColumns">The declared width of the first slice, or zero for a free-running slice.</param>
    /// <param name="secondAddress">The address signalled in the second slice.</param>
    /// <param name="cancellationToken">Cancels decoding the malformed packet.</param>
    /// <returns>The invalid data check.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(2, 1)]
    public async Task Decode_InvalidSliceCoverage_Throws(int firstSliceColumns, int secondAddress, CancellationToken cancellationToken)
    {
        const int Width = H263Format.MacroblockSide + H263Format.MacroblockSide;
        const int Height = H263Format.MacroblockSide;
        using var decoder = CreateDecoder(Width, Height);
        var data = MakeInvalidPicture(Width, Height, firstSliceColumns, secondAddress);
        await Assert.That(() => Decode(decoder, data, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Opens a profile 3 track and decodes its supported Annex K picture.</summary>
    /// <param name="cancellationToken">Cancels encoding, wrapping or decoding the picture.</param>
    /// <returns>The routed picture samples check.</returns>
    /// <exception cref="InvalidOperationException">The track could not be opened.</exception>
    [Test]
    public async Task Decode_ProfileThreeTrack_AcceptsFreeRunningSlices(CancellationToken cancellationToken)
    {
        const int Width = 176;
        const int Height = 144;
        const byte Profile = 3;
        const byte Level = 10;
        const uint Clock = 30_000;
        const uint Duration = 1_001;
        const byte Neutral = 128;
        var picture = new VideoFrame(Width, Height, 0);
        picture.Y.AsSpan().Fill(Neutral);
        picture.U.AsSpan().Fill(Neutral);
        picture.V.AsSpan().Fill(Neutral);
        var options = new H263EncoderOptions(H263MotionMode.ExtendedBounded, default, default, false, H263IntraPrediction.Disabled) { Slices = new(SliceLimit, 0, false) };
        var encoder = H263Encoder.Create(Width, Height, Quantizer, options);
        var elementary = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(picture, false, elementary, cancellationToken);
        var wrapped = new ArrayBufferWriter<byte>();
        ReadOnlySpan<H263ThreeGpSample> samples = [new(elementary.WrittenMemory, Duration, true)];
        ThreeGpH263Writer.Write(new(Width, Height, Clock, Profile, Level), samples, wrapped, cancellationToken);
        await using var stream = new MemoryStream(wrapped.WrittenMemory.ToArray());
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException("The 3GP file was not recognized.");
        using var decoder = VideoDecoders.Create(container.Tracks[0]) as H263Decoder ?? throw new InvalidOperationException("The H.263 track was not recognized.");
        var packet = new MediaPacket();
        var hasPacket = container.ReadPacket(packet);
        var decoded = Decode(decoder, packet.Data, cancellationToken);
        await Assert.That(hasPacket).IsTrue();
        await Assert.That(decoded.Y.AsSpan().ContainsAnyExcept(Neutral)).IsFalse();
    }

    /// <summary>Makes distinct constant luma macroblocks with uniform chroma.</summary>
    /// <returns>The source picture.</returns>
    private static VideoFrame MakePicture()
    {
        const int Neutral = 128;
        const int FirstSample = 96;
        const int Columns = PictureSide / H263Format.MacroblockSide;
        var frame = new VideoFrame(PictureSide, PictureSide, 0);
        frame.U.AsSpan().Fill(Neutral);
        frame.V.AsSpan().Fill(Neutral);
        for (var row = 0; row < PictureSide; row++)
        {
            for (var column = 0; column < PictureSide; column++)
            {
                frame.Y[(row * PictureSide) + column] = (byte)(FirstSample + ((row / H263Format.MacroblockSide) * Columns) + (column / H263Format.MacroblockSide));
            }
        }

        return frame;
    }

    /// <summary>Reads the abbreviated slice's first macroblock address.</summary>
    /// <param name="bytes">The coded picture.</param>
    /// <param name="cancellationToken">Cancels reading the picture header.</param>
    /// <returns>The first slice address.</returns>
    private static int ReadFirstAddress(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        const int AddressBits = 6;
        var reader = new MsbBitReader(bytes);
        _ = H263PictureHeader.Read(ref reader, default, cancellationToken);
        reader.Skip(1);
        return (int)reader.Read(AddressBits);
    }

    /// <summary>Writes two slice payloads with an invalid coverage layout.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="firstSliceColumns">The signalled width of the first slice.</param>
    /// <param name="secondAddress">The starting address of the second slice.</param>
    /// <returns>The malformed picture bytes.</returns>
    private static byte[] MakeInvalidPicture(int width, int height, int firstSliceColumns, int secondAddress)
    {
        const int BufferBytes = 64;
        Span<byte> bytes = stackalloc byte[BufferBytes];
        var writer = new MsbBitWriter(bytes);
        var source = H263CustomFormat.ForEncoding(width, height, default, H263MotionMode.ExtendedBounded);
        var coding = new H263PictureCoding(new(H263MotionMode.ExtendedBounded, false), default, false) { Slices = new(1, firstSliceColumns, true) };
        H263PictureHeader.WriteWithCoding(ref writer, source, default, Quantizer, predictive: false, coding);
        H263SliceHeaders.Write(ref writer, source.Geometry, new(0, firstSliceColumns, Quantizer), first: true, 0);
        WriteFlatMacroblock(ref writer);
        H263SliceHeaders.Write(ref writer, source.Geometry, new(secondAddress, firstSliceColumns == 0 ? 0 : 1, Quantizer), first: false, 0);
        WriteFlatMacroblock(ref writer);
        return bytes[..writer.Complete()].ToArray();
    }

    /// <summary>Writes an intra macroblock with six neutral constant coefficients.</summary>
    /// <param name="writer">The picture bit writer.</param>
    private static void WriteFlatMacroblock(scoped ref MsbBitWriter writer)
    {
        const uint EmptyLumaPattern = 0b0011;
        const int LumaPatternBits = 4;
        const int ConstantBits = 8;
        writer.Write(1, 1);
        writer.Write(EmptyLumaPattern, LumaPatternBits);
        for (var block = 0; block < H263ResidualBlocks.TotalBlocks; block++)
        {
            writer.Write(byte.MaxValue, ConstantBits);
        }
    }

    /// <summary>Opens the ordinary decoder entry point for the declared track size.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <returns>The sequence decoder.</returns>
    /// <exception cref="InvalidOperationException">The H.263 decoder was not selected.</exception>
    private static H263Decoder CreateDecoder(int width, int height) =>
        VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, width, height, default)) as H263Decoder
        ?? throw new InvalidOperationException("The H.263 decoder was not selected.");

    /// <summary>Decodes a picture without resetting the sequence reference.</summary>
    /// <param name="decoder">The active sequence decoder.</param>
    /// <param name="bytes">The coded picture.</param>
    /// <param name="cancellationToken">Cancels reconstructing the picture.</param>
    /// <returns>The displayed picture.</returns>
    private static VideoFrame Decode(H263Decoder decoder, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 1, false));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output, cancellationToken);
        return output.Single();
    }
}
