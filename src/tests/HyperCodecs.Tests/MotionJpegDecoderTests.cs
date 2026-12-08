// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests native JPEG video planes and the one-picture packet boundary.</summary>
public sealed partial class MotionJpegDecoderTests
{
    /// <summary>The test width, which does not align to the chroma or block grid.</summary>
    private const int Width = 23;

    /// <summary>The test height, which does not align to the chroma or block grid.</summary>
    private const int Height = 17;

    /// <summary>The presentation time, in seconds.</summary>
    private const double Time = 0.25;

    /// <summary>Checks luma and native chroma against the same image's expanded JPEG planes.</summary>
    /// <param name="sampling">The JPEG sampling factors.</param>
    /// <param name="horizontal">The horizontal subsampling divisor.</param>
    /// <param name="vertical">The vertical subsampling divisor.</param>
    /// <param name="token">Cancels JPEG work.</param>
    /// <returns>The plane-size, sample and timestamp assertions.</returns>
    [Test]
    [Arguments(JpegChromaSubsampling.Yuv444, 1, 1)]
    [Arguments(JpegChromaSubsampling.Yuv422, 2, 1)]
    [Arguments(JpegChromaSubsampling.Yuv420, 2, 2)]
    public async Task Decode_OddDimensions_PreservesNativeChroma(JpegChromaSubsampling sampling, int horizontal, int vertical, CancellationToken token)
    {
        var encoded = CreateImage(sampling, token);
        var planes = new byte[JpegPdfImages.GetInformation(encoded.WrittenSpan, token).ByteCount];
        _ = JpegPdfImages.Decode(encoded.WrittenSpan, planes, JpegPdfColorTransform.None, token);
        using var decoder = Open(Width, Height);
        List<VideoFrame> output = [];
        var packet = new MediaPacket();
        encoded.WrittenSpan.CopyTo(packet.Begin(0, encoded.WrittenCount, Time, 0, true));
        decoder.Decode(packet, output);
        var frame = output[0];
        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(frame.Time).IsEqualTo(Time);
        await Assert.That(frame.ChromaWidth).IsEqualTo((Width + horizontal - 1) / horizontal);
        await Assert.That(frame.ChromaHeight).IsEqualTo((Height + vertical - 1) / vertical);
        const int PlaneLength = Width * Height;
        await Assert.That(frame.Y.AsSpan().SequenceEqual(planes.AsSpan(0, PlaneLength))).IsTrue();
        await Assert.That(MatchesChroma(frame.U, planes.AsSpan(PlaneLength, PlaneLength), frame.ChromaWidth, horizontal, vertical)).IsTrue();
        await Assert.That(MatchesChroma(frame.V, planes.AsSpan(PlaneLength + PlaneLength), frame.ChromaWidth, horizontal, vertical)).IsTrue();
    }

    /// <summary>Checks that the decoder rejects a second image within one full-frame packet.</summary>
    /// <param name="token">Cancels creation of the JPEG packet.</param>
    /// <returns>The error and output-count checks.</returns>
    [Test]
    public async Task Decode_TwoImagesInOnePacket_RejectsWithoutPublishing(CancellationToken token)
    {
        var encoded = CreateImage(JpegChromaSubsampling.Yuv420, token);
        var packet = new MediaPacket();
        var payload = packet.Begin(0, encoded.WrittenCount + encoded.WrittenCount, Time, 0, true);
        encoded.WrittenSpan.CopyTo(payload);
        encoded.WrittenSpan.CopyTo(payload[encoded.WrittenCount..]);
        using var decoder = Open(Width, Height);
        List<VideoFrame> output = [];
        await Assert.That(() => decoder.Decode(packet, output)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
        encoded.WrittenSpan.CopyTo(packet.Begin(0, encoded.WrittenCount, Time, 0, true));
        decoder.Decode(packet, output);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Verifies field storage order, odd dimensions and vertical chroma expansion before weaving.</summary>
    /// <param name="order">The QuickTime field order value.</param>
    /// <param name="bottomFirst">Whether the odd rows are stored first.</param>
    /// <param name="markerless">Whether the fields use the markerless variant.</param>
    /// <param name="token">Cancels JPEG encoding or decoding.</param>
    /// <returns>Comparisons of the frame's luma and chroma planes against the separate JPEG fields.</returns>
    /// <exception cref="InvalidOperationException">The Motion JPEG A decoder is unavailable.</exception>
    [Test]
    [Arguments(0x01, false, false)]
    [Arguments(0x06, true, false)]
    [Arguments(0x09, false, false)]
    [Arguments(0x0E, true, false)]
    [Arguments(0x01, false, true)]
    [Arguments(0x06, true, true)]
    [Arguments(0x09, false, true)]
    [Arguments(0x0E, true, true)]
    public async Task DecodeQuickTime_TwoFields_WeavesTheDeclaredScanlineOrder(byte order, bool bottomFirst, bool markerless, CancellationToken token)
    {
        const int ChromaDivisor = 2;
        const int TopRows = (Height + 1) / ChromaDivisor;
        const int BottomRows = Height / ChromaDivisor;
        var top = CreateField(TopRows, TopRows, token);
        var bottom = CreateField(BottomRows, BottomRows, token);
        var sample = new ArrayBufferWriter<byte>();
        var first = bottomFirst ? bottom.WrittenSpan : top.WrittenSpan;
        var second = bottomFirst ? top.WrittenSpan : bottom.WrittenSpan;
        if (markerless)
        {
            QuickTimeMotionJpeg.WriteB(first, second, sample, token);
        }
        else
        {
            WriteField(sample, first, hasNext: true);
            WriteField(sample, second, hasNext: false);
        }

        var configuration = MotionJpegFieldCoding.CreateConfiguration([MotionJpegFieldCoding.MaximumFields, order], markerless, [], []);
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg, 0, 0, 0, Width, Height, configuration))
            ?? throw new InvalidOperationException("The QuickTime Motion JPEG decoder is unavailable.");
        var packet = new MediaPacket();
        sample.WrittenSpan.CopyTo(packet.Begin(0, sample.WrittenCount, Time, 0, true));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        var frame = output[0];
        const int ChromaWidth = (Width + 1) / ChromaDivisor;
        await Assert.That(frame.ChromaWidth).IsEqualTo(ChromaWidth);
        await Assert.That(frame.ChromaHeight).IsEqualTo(Height);
        await Assert.That(FieldMatches(frame, top.WrittenSpan, TopRows, 0, token)).IsTrue();
        await Assert.That(FieldMatches(frame, bottom.WrittenSpan, BottomRows, 1, token)).IsTrue();
    }

    /// <summary>Checks the current APP1 writer and the markerless writer on samples carrying a full picture.</summary>
    /// <param name="markerless">Whether to write Motion JPEG B instead of A.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The native plane comparisons against the original JPEG.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeQuickTime_SinglePicture_PreservesAllThreePlanes(bool markerless, CancellationToken token)
    {
        var encoded = CreateImage(JpegChromaSubsampling.Yuv420, token);
        var sample = new ArrayBufferWriter<byte>();
        if (markerless)
        {
            QuickTimeMotionJpeg.WriteB(encoded.WrittenSpan, [], sample, token);
        }
        else
        {
            QuickTimeMotionJpeg.WriteA(encoded.WrittenSpan, [], sample, token);
        }

        var configuration = MotionJpegFieldCoding.CreateConfiguration([1, 0], markerless, [], []);
        var actual = DecodeSample(sample.WrittenSpan, configuration);
        var expected = DecodeSample(encoded.WrittenSpan, default);
        await Assert.That(actual.Y.AsSpan().SequenceEqual(expected.Y)).IsTrue();
        await Assert.That(actual.U.AsSpan().SequenceEqual(expected.U)).IsTrue();
        await Assert.That(actual.V.AsSpan().SequenceEqual(expected.V)).IsTrue();
    }

    /// <summary>Checks default table atoms and the implicit scan and data offsets of an original Motion JPEG B header.</summary>
    /// <param name="token">Cancels JPEG encoding or decoding.</param>
    /// <returns>Comparisons of the native planes against the unchanged JPEG.</returns>
    [Test]
    public async Task DecodeQuickTime_MarkerlessWithDefaultTables_PreservesAllThreePlanes(CancellationToken token)
    {
        const int QuantisationOffset = 20;
        const int HuffmanOffset = 24;
        const int ScanOffset = 32;
        var encoded = CreateImage(JpegChromaSubsampling.Yuv422, token);
        var sample = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteB(encoded.WrittenSpan, [], sample, token);
        var abbreviated = sample.WrittenSpan.ToArray();
        var quantisation = TablePayload(abbreviated, QuantisationOffset);
        var huffman = TablePayload(abbreviated, HuffmanOffset);
        var configuration = MotionJpegFieldCoding.CreateConfiguration([1, 0], true, quantisation, huffman);
        abbreviated.AsSpan(QuantisationOffset, sizeof(ulong)).Clear();
        abbreviated.AsSpan(ScanOffset, sizeof(ulong)).Clear();
        var actual = DecodeSample(abbreviated, configuration);
        var expected = DecodeSample(encoded.WrittenSpan, default);
        await Assert.That(actual.Y.AsSpan().SequenceEqual(expected.Y)).IsTrue();
        await Assert.That(actual.U.AsSpan().SequenceEqual(expected.U)).IsTrue();
        await Assert.That(actual.V.AsSpan().SequenceEqual(expected.V)).IsTrue();
    }

    /// <summary>Finds a table's definitions in a sample generated by the markerless writer.</summary>
    /// <param name="source">The encoded sample.</param>
    /// <param name="position">The position of the table offset field.</param>
    /// <returns>The definitions without the JPEG length word.</returns>
    private static ReadOnlySpan<byte> TablePayload(ReadOnlySpan<byte> source, int position)
    {
        var part = source[BinaryPrimitives.ReadInt32BigEndian(source[position..])..];
        return JpegHeader.ReadSegment(ref part);
    }

    /// <summary>Decodes one complete picture through the video registry.</summary>
    /// <param name="source">The encoded picture.</param>
    /// <param name="configuration">The track setup or empty for a plain JPEG.</param>
    /// <returns>The output picture.</returns>
    /// <exception cref="InvalidOperationException">There is no decoder for this configuration.</exception>
    private static VideoFrame DecodeSample(ReadOnlySpan<byte> source, ReadOnlyMemory<byte> configuration)
    {
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg, 0, 0, 0, Width, Height, configuration))
            ?? throw new InvalidOperationException("The QuickTime Motion JPEG decoder is unavailable.");
        var packet = new MediaPacket();
        source.CopyTo(packet.Begin(0, source.Length, Time, 0, true));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        return output[0];
    }

    /// <summary>Generates a coloured JPEG with differing samples.</summary>
    /// <param name="sampling">The JPEG sample layout.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The compressed image.</returns>
    private static ArrayBufferWriter<byte> CreateImage(JpegChromaSubsampling sampling, CancellationToken token)
    {
        const int RedGreenBlueChannels = 3;
        const int Quality = 95;
        var input = new byte[Width * Height * RedGreenBlueChannels];
        new SeededRandom(Width).NextBytes(input);
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(input, new(Width, Height), Quality, sampling, output, token);
        return output;
    }

    /// <summary>Encodes one field with 4:2:0 sampling and deterministic pixel variation.</summary>
    /// <param name="height">The row count of the field.</param>
    /// <param name="seed">The seed for the field colours.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The complete baseline JPEG.</returns>
    private static ArrayBufferWriter<byte> CreateField(int height, int seed, CancellationToken token)
    {
        const int RedGreenBlueChannels = 3;
        const int Quality = 92;
        var input = new byte[Width * height * RedGreenBlueChannels];
        new SeededRandom(seed).NextBytes(input);
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(input, new(Width, height), Quality, JpegChromaSubsampling.Yuv420, output, token);
        return output;
    }

    /// <summary>Writes one APP1-wrapped JPEG field with recorded alignment padding.</summary>
    /// <param name="sample">The sample being assembled.</param>
    /// <param name="field">The baseline JPEG.</param>
    /// <param name="hasNext">Whether a second field follows.</param>
    private static void WriteField(ArrayBufferWriter<byte> sample, ReadOnlySpan<byte> field, bool hasNext)
    {
        const int HeaderBytes = 36;
        const int PaddingBytes = 3;
        var length = field.Length + HeaderBytes;
        var padded = length + PaddingBytes;
        var start = sample.GetSpan(padded)[..padded];
        start.Clear();
        ReadOnlySpan<byte> prefix = [0xFF, 0xD8, 0xFF, 0xE1, 0, 0x22, 0, 0, 0, 0];
        prefix.CopyTo(start);
        "mjpg"u8.CopyTo(start[prefix.Length..]);
        var quantities = start[(prefix.Length + sizeof(uint))..];
        BinaryPrimitives.WriteInt32BigEndian(quantities, length);
        BinaryPrimitives.WriteInt32BigEndian(quantities[sizeof(uint)..], padded);
        BinaryPrimitives.WriteInt32BigEndian(quantities[sizeof(ulong)..], hasNext ? padded : 0);
        field[sizeof(ushort)..].CopyTo(start[(HeaderBytes + sizeof(ushort))..]);
        sample.Advance(padded);
    }

    /// <summary>Checks a woven field against the corresponding JPEG's independently decoded component planes.</summary>
    /// <param name="frame">The interlaced video output.</param>
    /// <param name="jpeg">The baseline JPEG for this field.</param>
    /// <param name="rows">The visible height of the field.</param>
    /// <param name="parity">The first row occupied by the field.</param>
    /// <param name="token">Cancels the reference decode.</param>
    /// <returns>Whether all luma and chroma samples agree.</returns>
    private static bool FieldMatches(VideoFrame frame, ReadOnlySpan<byte> jpeg, int rows, int parity, CancellationToken token)
    {
        const int FieldCount = MotionJpegFieldCoding.MaximumFields;
        const int HorizontalDivisor = 2;
        var expected = new byte[JpegPdfImages.GetInformation(jpeg, token).ByteCount];
        _ = JpegPdfImages.Decode(jpeg, expected, JpegPdfColorTransform.None, token);
        var plane = Width * rows;
        for (var row = 0; row < rows; row++)
        {
            var line = (row * FieldCount) + parity;
            if (!frame.Y.AsSpan(line * Width, Width).SequenceEqual(expected.AsSpan(row * Width, Width)))
            {
                return false;
            }

            for (var x = 0; x < frame.ChromaWidth; x++)
            {
                var index = (line * frame.ChromaWidth) + x;
                var source = (row * Width) + (x * HorizontalDivisor);
                if (frame.U[index] != expected[plane + source] || frame.V[index] != expected[plane + plane + source])
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Creates a decoder through the public video registry.</summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidOperationException">The registry does not support Motion JPEG.</exception>
    private static VideoDecoder Open(int width, int height) =>
        VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg, 0, 0, 0, width, height, default))
        ?? throw new InvalidOperationException("The Motion JPEG decoder is unavailable.");

    /// <summary>Compares every native chroma sample with its value on the expanded grid.</summary>
    /// <param name="chroma">The native JPEG chroma plane.</param>
    /// <param name="expanded">The expanded JPEG chroma plane.</param>
    /// <param name="width">The native chroma width.</param>
    /// <param name="horizontal">The enlargement factor for columns.</param>
    /// <param name="vertical">The enlargement factor for rows.</param>
    /// <returns>Whether every sample matches.</returns>
    private static bool MatchesChroma(ReadOnlySpan<byte> chroma, ReadOnlySpan<byte> expanded, int width, int horizontal, int vertical)
    {
        for (var index = 0; index < chroma.Length; index++)
        {
            var offset = ((index / width) * vertical * Width) + ((index % width) * horizontal);
            if (chroma[index] != expanded[offset])
            {
                return false;
            }
        }

        return true;
    }
}
