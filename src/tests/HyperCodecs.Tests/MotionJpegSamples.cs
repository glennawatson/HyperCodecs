// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Builds valid Motion JPEG and Motion JPEG 2000 samples for the fuzz tests to damage.</summary>
internal static class MotionJpegSamples
{
    /// <summary>The declared width of the pictures.</summary>
    internal const int Width = 23;

    /// <summary>The declared height of the pictures.</summary>
    internal const int Height = 17;

    /// <summary>The seed of the full picture.</summary>
    private const int FullSeed = 1;

    /// <summary>The seed of the wide chroma picture.</summary>
    private const int WideSeed = 2;

    /// <summary>The seed of the top field.</summary>
    private const int TopSeed = 3;

    /// <summary>The seed of the bottom field.</summary>
    private const int BottomSeed = 4;

    /// <summary>The number of fields in an interlaced picture.</summary>
    private const int Fields = 2;

    /// <summary>The colour channels of a source picture.</summary>
    private const int Channels = 3;

    /// <summary>The JPEG quality.</summary>
    private const int Quality = 90;

    /// <summary>The field order value for a top field first picture.</summary>
    private const byte TopFirst = 1;

    /// <summary>The field order value for a bottom field first picture.</summary>
    private const byte BottomFirst = 6;

    /// <summary>The bytes before the table offsets of a markerless sample.</summary>
    private const int QuantisationOffset = 20;

    /// <summary>The position of the scan offset of a markerless sample.</summary>
    private const int ScanOffset = 32;

    /// <summary>The position of the Huffman table offset of a markerless sample.</summary>
    private const int HuffmanOffset = 24;

    /// <summary>The size of the header of a box.</summary>
    private const int BoxHeader = sizeof(ulong);

    /// <summary>The luma value of a grayscale field.</summary>
    private const int GrayValue = 90;

    /// <summary>Builds the samples.</summary>
    /// <returns>Plain JPEG, QuickTime A and B, and Motion JPEG 2000 samples, with one or two fields.</returns>
    internal static MotionJpegSample[] Build()
    {
        var token = CancellationToken.None;
        var full = Jpeg(Height, JpegChromaSubsampling.Yuv420, FullSeed);
        var wide = Jpeg(Height, JpegChromaSubsampling.Yuv422, WideSeed);
        var top = Jpeg((Height + 1) / Fields, JpegChromaSubsampling.Yuv420, TopSeed);
        var bottom = Jpeg(Height / Fields, JpegChromaSubsampling.Yuv420, BottomSeed);
        List<MotionJpegSample> samples = [];
        samples.Add(new(MediaCodec.MotionJpeg, full, [], Width, Height));
        samples.Add(new(MediaCodec.MotionJpeg, wide, [], Width, Height));
        samples.Add(Quick(false, full, [], TopFirst, token));
        samples.Add(Quick(false, top, bottom, TopFirst, token));
        samples.Add(Quick(true, full, [], TopFirst, token));
        samples.Add(Quick(true, top, bottom, TopFirst, token));
        samples.Add(Quick(true, bottom, top, BottomFirst, token));
        samples.Add(MarkerlessWithDefaultTables(wide, token));
        samples.AddRange(Jpeg2000(token));
        return [.. samples];
    }

    /// <summary>Encodes a picture of random colours.</summary>
    /// <param name="height">The rows.</param>
    /// <param name="sampling">The chroma layout.</param>
    /// <param name="seed">The seed of the colours.</param>
    /// <returns>The JPEG.</returns>
    private static byte[] Jpeg(int height, JpegChromaSubsampling sampling, int seed)
    {
        var input = new byte[Width * height * Channels];
        new SeededRandom(seed).NextBytes(input);
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(input, new(Width, height), Quality, sampling, output, CancellationToken.None);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes a QuickTime sample.</summary>
    /// <param name="markerless">Whether to write the B variant.</param>
    /// <param name="first">The first field.</param>
    /// <param name="second">The second field, or empty.</param>
    /// <param name="order">The field order value.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The sample.</returns>
    private static MotionJpegSample Quick(bool markerless, byte[] first, byte[] second, byte order, CancellationToken token)
    {
        var sample = new ArrayBufferWriter<byte>();
        if (markerless)
        {
            QuickTimeMotionJpeg.WriteB(first, second, sample, token);
        }
        else
        {
            QuickTimeMotionJpeg.WriteA(first, second, sample, token);
        }

        var fields = (byte)(second.Length == 0 ? 1 : Fields);
        return new(MediaCodec.MotionJpeg, sample.WrittenSpan.ToArray(), MotionJpegFieldCoding.CreateConfiguration([fields, second.Length == 0 ? (byte)0 : order], markerless, [], []), Width, Height);
    }

    /// <summary>Writes a markerless sample whose table offsets are zero, so the default tables of the track configuration are used.</summary>
    /// <param name="image">The JPEG.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The sample.</returns>
    private static MotionJpegSample MarkerlessWithDefaultTables(byte[] image, CancellationToken token)
    {
        var sample = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteB(image, [], sample, token);
        var data = sample.WrittenSpan.ToArray();
        var configuration = MotionJpegFieldCoding.CreateConfiguration([1, 0], true, Table(data, QuantisationOffset), Table(data, HuffmanOffset));
        data.AsSpan(QuantisationOffset, sizeof(ulong)).Clear();
        data.AsSpan(ScanOffset, sizeof(ulong)).Clear();
        return new(MediaCodec.MotionJpeg, data, configuration, Width, Height);
    }

    /// <summary>Finds the definitions of a table in a markerless sample.</summary>
    /// <param name="source">The sample.</param>
    /// <param name="position">The position of the offset of the table.</param>
    /// <returns>The definitions.</returns>
    private static byte[] Table(byte[] source, int position)
    {
        ReadOnlySpan<byte> part = source.AsSpan(BinaryPrimitives.ReadInt32BigEndian(source.AsSpan(position)));
        return JpegHeader.ReadSegment(ref part).ToArray();
    }

    /// <summary>Builds Motion JPEG 2000 samples with one and two fields.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The samples.</returns>
    private static MotionJpegSample[] Jpeg2000(CancellationToken token)
    {
        var whole = Gray(Height, token);
        var top = Gray((Height + 1) / Fields, token);
        var bottom = Gray(Height / Fields, token);
        var single = new ArrayBufferWriter<byte>();
        MotionJpeg2000.WriteSample(whole, [], single, token);
        var pair = new ArrayBufferWriter<byte>();
        MotionJpeg2000.WriteSample(top, bottom, pair, token);
        var configuration = new ArrayBufferWriter<byte>();
        Box(configuration, "fiel"u8, [Fields, TopFirst]);
        return
        [
            new(MediaCodec.MotionJpeg2000, single.WrittenSpan.ToArray(), [], Width, Height),
            new(MediaCodec.MotionJpeg2000, pair.WrittenSpan.ToArray(), configuration.WrittenSpan.ToArray(), Width, Height),
        ];
    }

    /// <summary>Encodes a grayscale codestream.</summary>
    /// <param name="height">The rows.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Gray(int height, CancellationToken token)
    {
        var size = new ImageSize(Width, height);
        var samples = new int[Width * height];
        samples.AsSpan().Fill(GrayValue);
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [new(size, 0, 0, 0, 1, 1, new(VideoFrame.ByteSampleBits, false))], Jpeg2000EncodingOptions.Default, output, token);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes a box.</summary>
    /// <param name="output">The destination.</param>
    /// <param name="tag">The box type.</param>
    /// <param name="payload">The payload.</param>
    private static void Box(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> tag, ReadOnlySpan<byte> payload)
    {
        var size = BoxHeader + payload.Length;
        var bytes = output.GetSpan(size);
        BinaryPrimitives.WriteInt32BigEndian(bytes, size);
        tag.CopyTo(bytes[sizeof(uint)..]);
        payload.CopyTo(bytes[BoxHeader..]);
        output.Advance(size);
    }
}
