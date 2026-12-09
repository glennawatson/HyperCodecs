// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests how the Motion JPEG decoder refuses damaged pictures and fields.</summary>
public sealed partial class MotionJpegDecoderTests
{
    /// <summary>The marker byte of a baseline frame.</summary>
    private const byte LuminanceFrame = 0xC0;

    /// <summary>The distance from a frame marker to its height word.</summary>
    private const int FrameHeightOffset = 5;

    /// <summary>The distance from a frame marker to its width word.</summary>
    private const int FrameWidthOffset = 7;

    /// <summary>The bytes at the end of a sample that hold the end marker and padding.</summary>
    private const int TailBytes = 8;

    /// <summary>The bytes of entropy data to overwrite before the tail.</summary>
    private const int DamagedBytes = 32;

    /// <summary>Checks that a picture that is wider than the track is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PictureOfTheWrongWidth_ThrowsInvalidData()
    {
        var wrong = Gray(Height, Width + 1);
        await Assert.That(() => DecodeSample(wrong.WrittenSpan, default)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a pair of fields whose second field has the wrong size is refused.</summary>
    /// <param name="wrongWidth">Whether the second field is too wide instead of too tall.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DecodeQuickTime_SecondFieldOfTheWrongSize_ThrowsInvalidData(bool wrongWidth)
    {
        var top = CreateField((Height + 1) / FieldDivisor, 1, CancellationToken.None);
        var bottom = CreateField(Height / FieldDivisor, FieldDivisor, CancellationToken.None);
        var pair = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteA(top.WrittenSpan, bottom.WrittenSpan, pair, CancellationToken.None);
        var damaged = pair.WrittenSpan.ToArray();
        var frame = damaged.AsSpan().LastIndexOf((ReadOnlySpan<byte>)[byte.MaxValue, LuminanceFrame]);
        BinaryPrimitives.WriteUInt16BigEndian(damaged.AsSpan(frame + (wrongWidth ? FrameWidthOffset : FrameHeightOffset)), (ushort)(wrongWidth ? Width + 1 : Height));
        var configuration = MotionJpegFieldCoding.CreateConfiguration([FieldDivisor, 1], false, [], []);
        await Assert.That(() => DecodeSample(damaged, configuration)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that damaged entropy data in the second field is refused after the frame was rented.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeQuickTime_DamagedSecondField_ThrowsInvalidData()
    {
        var top = CreateField((Height + 1) / FieldDivisor, 1, CancellationToken.None);
        var bottom = CreateField(Height / FieldDivisor, FieldDivisor, CancellationToken.None);
        var pair = new ArrayBufferWriter<byte>();
        QuickTimeMotionJpeg.WriteA(top.WrittenSpan, bottom.WrittenSpan, pair, CancellationToken.None);
        var damaged = pair.WrittenSpan.ToArray();
        for (var index = damaged.Length - TailBytes - DamagedBytes; index < damaged.Length - TailBytes; index += FieldDivisor)
        {
            damaged[index] = byte.MaxValue;
            damaged[index + 1] = 0;
        }

        var configuration = MotionJpegFieldCoding.CreateConfiguration([FieldDivisor, 1], false, [], []);
        await Assert.That(() => DecodeSample(damaged, configuration)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a track whose field metadata is invalid has no decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_InvalidFieldMetadata_GivesNoDecoder()
    {
        byte[] configuration = [(byte)'m', (byte)'j', (byte)'p', (byte)'a', byte.MaxValue, byte.MaxValue];
        var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.MotionJpeg, 0, 0, 0, Width, Height, configuration));
        await Assert.That(decoder).IsNull();
    }
}
