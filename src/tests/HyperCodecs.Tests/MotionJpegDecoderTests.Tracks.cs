// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests how the Motion JPEG decoder treats grayscale pictures, tracks and recycled frames, and what the QuickTime writer refuses.</summary>
public sealed partial class MotionJpegDecoderTests
{
    /// <summary>The luma value of the gray test picture.</summary>
    private const byte GrayLevel = 77;

    /// <summary>The neutral chroma value.</summary>
    private const byte Neutral = 128;

    /// <summary>The quality of the pictures.</summary>
    private const int PictureQuality = 90;

    /// <summary>The number of fields in an interlaced picture.</summary>
    private const int FieldDivisor = 2;

    /// <summary>The channels of a picture with four colour components.</summary>
    private const int FourChannels = 4;

    /// <summary>The ten bit sample precision.</summary>
    private const int ExtraPrecision = 10;

    /// <summary>Checks that a grayscale picture gets neutral chroma planes, whether progressive or interlaced.</summary>
    /// <param name="fields">Whether the picture is stored as two fields.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_GrayPicture_HasNeutralChroma(bool fields)
    {
        var frame = fields ? DecodeGrayFields() : DecodeSample(Gray(Height).WrittenSpan, default);
        await Assert.That(frame.Y.AsSpan().ContainsAnyExcept(GrayLevel)).IsFalse();
        await Assert.That(frame.U.AsSpan().ContainsAnyExcept(Neutral)).IsFalse();
        await Assert.That(frame.V.AsSpan().ContainsAnyExcept(Neutral)).IsFalse();
    }

    /// <summary>Checks that a picture of the wrong size, and pictures that are not baseline, are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PictureOfTheWrongSize_ThrowsInvalidData()
    {
        var wrong = Gray(Height + 1);
        await Assert.That(() => DecodeSample(wrong.WrittenSpan, default)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a picture with four colour components is not supported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FourComponentPicture_ThrowsNotSupported()
    {
        var pixels = new byte[Width * Height * FourChannels];
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeCyanMagentaYellowBlack32(pixels, new(Width, Height), PictureQuality, output, CancellationToken.None);
        await Assert.That(() => DecodeSample(output.WrittenSpan, default)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a sample with a missing or extra second field is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeQuickTime_MissingOrExtraField_ThrowsInvalidData()
    {
        var top = CreateField((Height + 1) / FieldDivisor, 1, CancellationToken.None);
        var bottom = CreateField(Height / FieldDivisor, FieldDivisor, CancellationToken.None);
        var single = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteA(top.WrittenSpan, [], single, CancellationToken.None);
        var pair = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteA(top.WrittenSpan, bottom.WrittenSpan, pair, CancellationToken.None);
        var twoFields = MotionJpegFieldCoding.CreateConfiguration([FieldDivisor, 1], false, [], []);
        var oneField = MotionJpegFieldCoding.CreateConfiguration([1, 0], false, [], []);
        await Assert.That(() => DecodeSample(single.WrittenSpan, twoFields)).Throws<InvalidDataException>();
        await Assert.That(() => DecodeSample(pair.WrittenSpan, oneField)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a field of the wrong size is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeQuickTime_FieldOfTheWrongSize_ThrowsInvalidData()
    {
        var wrong = CreateField(Height + 1, 1, CancellationToken.None);
        var sample = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteA(wrong.WrittenSpan, [], sample, CancellationToken.None);
        var configuration = MotionJpegFieldCoding.CreateConfiguration([1, 0], false, [], []);
        await Assert.That(() => DecodeSample(sample.WrittenSpan, configuration)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the decoder reuses a recycled frame, ignores others, and refuses use after disposal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The decoder was not made.</exception>
    [Test]
    public async Task Recycle_Frames_AreReusedOnlyWhenTheyFit()
    {
        var decoder = Open(Width, Height);
        var sample = Gray(Height);
        var packet = new MediaPacket();
        sample.WrittenSpan.CopyTo(packet.Begin(0, sample.WrittenCount, Time, 0, true));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        decoder.Recycle(new(Width + 1, Height, 0));
        decoder.Recycle(new(Width, Height, 0, 1, 1, ExtraPrecision));
        decoder.Recycle(output[0]);
        decoder.Decode(packet, output);
        await Assert.That(output[1]).IsSameReferenceAs(output[0]);
        await Assert.That(() => decoder.Recycle(TestArguments.Null<VideoFrame>())).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Flush(TestArguments.Null<List<VideoFrame>>())).Throws<ArgumentNullException>();
        decoder.Flush(output);
        decoder.Dispose();
        decoder.Recycle(new(Width, Height, 0));
        await Assert.That(() => decoder.Decode(packet, output)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks the reorder depth that tracks get.</summary>
    /// <param name="width">The track width.</param>
    /// <param name="height">The track height.</param>
    /// <param name="invalidConfiguration">Whether the configuration is a damaged QuickTime description.</param>
    /// <param name="depth">The expected depth.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Width, Height, false, 0)]
    [Arguments(0, Height, false, -1)]
    [Arguments(Width, 0, false, -1)]
    [Arguments(Width, Height, true, -1)]
    public async Task ReorderDepth_Track_IsZeroOnlyForSupportedTracks(int width, int height, bool invalidConfiguration, int depth)
    {
        byte[] configuration = invalidConfiguration ? [1, 0, 1] : [];
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.MotionJpeg, 0, 0, 0, width, height, configuration);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(depth);
    }

    /// <summary>Checks that the QuickTime writer refuses fields that cannot go together, input that is not baseline, and output that overlaps its input.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteA_FieldsThatCannotGoTogether_Throws()
    {
        var top = CreateField((Height + 1) / FieldDivisor, 1, CancellationToken.None).WrittenSpan.ToArray();
        var tall = CreateField(Height, 1, CancellationToken.None).WrittenSpan.ToArray();
        var narrow = Gray(Height, Width - 1).WrittenSpan.ToArray();
        await Assert.That(() => QuickTimeMotionJpeg.WriteA(top, tall, new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => QuickTimeMotionJpeg.WriteA(top, narrow, new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<ArgumentException>();
        var backing = new byte[top.Length * FieldDivisor * FieldDivisor];
        top.CopyTo(backing, 0);
        await Assert.That(() => WriteOverlapping(backing, top.Length, false)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => WriteOverlapping(backing, top.Length, true)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => QuickTimeMotionJpeg.WriteA(top, [], TestArguments.Null<IBufferWriter<byte>>(), CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that the QuickTime writer refuses a JPEG that is not baseline.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteA_ProgressiveInput_ThrowsNotSupported()
    {
        var pixels = new byte[Width * Height];
        var output = new ArrayBufferWriter<byte>();
        var options = new JpegEncodingOptions(PictureQuality, 0) { Progressive = true };
        JpegEncoder.EncodeGray(pixels, new(Width, Height), options, output, CancellationToken.None);
        var bytes = output.WrittenSpan.ToArray();
        await Assert.That(() => QuickTimeMotionJpeg.WriteA(bytes, [], new ArrayBufferWriter<byte>(), CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>Writes a sample into a buffer that holds its input.</summary>
    /// <param name="backing">The buffer that starts with the JPEG.</param>
    /// <param name="length">The bytes of the JPEG.</param>
    /// <param name="markerless">Whether to write the B variant.</param>
    private static void WriteOverlapping(byte[] backing, int length, bool markerless)
    {
        var window = backing.AsSpan(0, length);
        var writer = new OverlappingWriter(backing);
        if (markerless)
        {
            QuickTimeMotionJpeg.WriteB(window, [], writer, CancellationToken.None);
        }
        else
        {
            QuickTimeMotionJpeg.WriteA(window, [], writer, CancellationToken.None);
        }
    }

    /// <summary>Decodes a gray picture stored as two fields.</summary>
    /// <returns>The frame.</returns>
    private static VideoFrame DecodeGrayFields()
    {
        var top = Gray((Height + 1) / FieldDivisor).WrittenSpan.ToArray();
        var bottom = Gray(Height / FieldDivisor).WrittenSpan.ToArray();
        var sample = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteA(top, bottom, sample, CancellationToken.None);
        return DecodeSample(sample.WrittenSpan, MotionJpegFieldCoding.CreateConfiguration([FieldDivisor, 1], false, [], []));
    }

    /// <summary>Encodes a gray picture of the test width.</summary>
    /// <param name="height">The rows.</param>
    /// <returns>The JPEG.</returns>
    private static ArrayBufferWriter<byte> Gray(int height) => Gray(height, Width);

    /// <summary>Encodes a gray picture.</summary>
    /// <param name="height">The rows.</param>
    /// <param name="width">The columns.</param>
    /// <returns>The JPEG.</returns>
    private static ArrayBufferWriter<byte> Gray(int height, int width)
    {
        var pixels = new byte[width * height];
        pixels.AsSpan().Fill(GrayLevel);
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray(pixels, new(width, height), PictureQuality, output, CancellationToken.None);
        return output;
    }
}
