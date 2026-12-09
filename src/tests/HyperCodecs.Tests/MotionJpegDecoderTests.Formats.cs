// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests how the Motion JPEG decoder treats pictures whose process, precision or sampling is unusual.</summary>
public sealed partial class MotionJpegDecoderTests
{
    /// <summary>The marker byte of a lossless JPEG frame.</summary>
    private const byte LosslessFrame = 0xC3;

    /// <summary>The precision that a baseline JPEG may not have.</summary>
    private const byte TwelveBits = 12;

    /// <summary>The distance from the first byte of the frame marker to its precision byte.</summary>
    private const int PrecisionOffset = 4;

    /// <summary>The distance from the first byte of the frame marker to the sampling byte of the first component.</summary>
    private const int FirstSamplingOffset = 11;

    /// <summary>The bytes of each component in the frame header.</summary>
    private const int ComponentBytes = 3;

    /// <summary>The luma sampling of a picture whose chroma is a quarter as wide.</summary>
    private const byte QuarterWide = 0x41;

    /// <summary>The luma sampling that has no power-of-two ratio to the chroma.</summary>
    private const byte ThreeWide = 0x31;

    /// <summary>The sampling of a chroma component that is not subsampled.</summary>
    private const byte Whole = 0x11;

    /// <summary>The sampling of a chroma component that is twice as tall as the other.</summary>
    private const byte Tall = 0x12;

    /// <summary>Checks that a reset leaves the decoder able to decode, since each picture stands alone.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_AfterAPicture_DecodesTheNextOne(CancellationToken token)
    {
        using var decoder = Open(Width, Height);
        var image = CreateImage(JpegChromaSubsampling.Yuv420, token);
        var packet = new MediaPacket();
        image.WrittenSpan.CopyTo(packet.Begin(0, image.WrittenCount, Time, 0, true));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        decoder.Reset();
        decoder.Decode(packet, output);
        await Assert.That(output.Count).IsEqualTo(FieldDivisor);
    }

    /// <summary>Checks that a lossless frame, and a frame of twelve bit samples, are not supported.</summary>
    /// <param name="lossless">Whether to make the frame lossless instead of twelve bit.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_LosslessOrTwelveBitFrame_IsRefused(bool lossless, CancellationToken token)
    {
        var bytes = CreateImage(JpegChromaSubsampling.Yuv420, token).WrittenSpan.ToArray();
        var frame = FrameMarker(bytes);
        if (lossless)
        {
            bytes[frame + 1] = LosslessFrame;
        }
        else
        {
            bytes[frame + PrecisionOffset] = TwelveBits;
        }

        await Assert.That(OutcomeOf(bytes)).IsEqualTo(Decoded.Unsupported);
    }

    /// <summary>Checks that pictures whose chroma sampling is unusual are decoded or rejected with a format error, whichever the ratio.</summary>
    /// <param name="luma">The sampling byte of luma.</param>
    /// <param name="blue">The sampling byte of the blue difference.</param>
    /// <param name="red">The sampling byte of the red difference.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(QuarterWide, Whole, Whole)]
    [Arguments(ThreeWide, Whole, Whole)]
    [Arguments(Whole, Whole, Tall)]
    public async Task Decode_UnusualSampling_IsDecodedOrRejectedWithAFormatError(byte luma, byte blue, byte red, CancellationToken token)
    {
        var bytes = CreateImage(JpegChromaSubsampling.Yuv420, token).WrittenSpan.ToArray();
        var frame = FrameMarker(bytes);
        bytes[frame + FirstSamplingOffset] = luma;
        bytes[frame + FirstSamplingOffset + ComponentBytes] = blue;
        bytes[frame + FirstSamplingOffset + (ComponentBytes * FieldDivisor)] = red;
        await Assert.That(OutcomeOf(bytes)).IsNotEqualTo(Decoded.Other);
    }

    /// <summary>Checks that fields whose chroma is sampled differently are woven with full-width chroma.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeQuickTime_FieldsWithDifferentSampling_GiveFullWidthChroma(CancellationToken token)
    {
        var top = EncodeField((Height + 1) / FieldDivisor, JpegChromaSubsampling.Yuv420, token);
        var bottom = EncodeField(Height / FieldDivisor, JpegChromaSubsampling.Yuv444, token);
        var sample = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteA(top.WrittenSpan, bottom.WrittenSpan, sample, token);
        var configuration = MotionJpegFieldCoding.CreateConfiguration([FieldDivisor, 1], false, [], []);
        var frame = DecodeSample(sample.WrittenSpan, configuration);
        await Assert.That(frame.ChromaWidth).IsEqualTo(Width);
    }

    /// <summary>Finds the frame marker of a JPEG.</summary>
    /// <param name="jpeg">The JPEG.</param>
    /// <returns>The index of the first byte of the baseline frame marker.</returns>
    private static int FrameMarker(ReadOnlySpan<byte> jpeg) => jpeg.IndexOf((ReadOnlySpan<byte>)[0xFF, 0xC0]);

    /// <summary>Decodes a damaged picture and says what happened.</summary>
    /// <param name="jpeg">The picture.</param>
    /// <returns>Whether it decoded, was refused as unsupported or invalid, or did something else.</returns>
    private static Decoded OutcomeOf(byte[] jpeg)
    {
        try
        {
            _ = DecodeSample(jpeg, default);
            return Decoded.Frame;
        }
        catch (InvalidDataException)
        {
            return Decoded.Refused;
        }
        catch (NotSupportedException)
        {
            return Decoded.Unsupported;
        }
    }

    /// <summary>Encodes a field with a chroma sampling.</summary>
    /// <param name="height">The rows of the field.</param>
    /// <param name="sampling">The chroma sampling.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The JPEG.</returns>
    private static ArrayBufferWriter<byte> EncodeField(int height, JpegChromaSubsampling sampling, CancellationToken token)
    {
        const int RedGreenBlueChannels = 3;
        const int Quality = 92;
        var input = new byte[Width * height * RedGreenBlueChannels];
        new SeededRandom(height).NextBytes(input);
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(input, new(Width, height), Quality, sampling, output, token);
        return output;
    }
}
