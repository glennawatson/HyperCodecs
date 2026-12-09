// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Checks the tags in the first frame of an MP3 stream and the configuration made from them.</summary>
public sealed class Mp3StreamTagTests
{
    /// <summary>The bytes of the frames the tests build.</summary>
    private const int FrameBytes = 417;

    /// <summary>The bytes of the header and side information of an MPEG 1 stereo frame.</summary>
    private const int TagAt = 36;

    /// <summary>The bytes of a checksum.</summary>
    private const int ChecksumBytes = 2;

    /// <summary>The flag of a frame count.</summary>
    private const int FramesFlag = 1;

    /// <summary>The flag of a byte count.</summary>
    private const int BytesFlag = 2;

    /// <summary>The flag of a table of contents.</summary>
    private const int TableFlag = 4;

    /// <summary>The flag of a quality.</summary>
    private const int QualityFlag = 8;

    /// <summary>All the flags.</summary>
    private const int AllFlags = FramesFlag | BytesFlag | TableFlag | QualityFlag;

    /// <summary>The frames a test tag states.</summary>
    private const int TagFrames = 1234;

    /// <summary>The delay a test tag states.</summary>
    private const int TagDelay = 576;

    /// <summary>The padding a test tag states.</summary>
    private const int TagPadding = 1105;

    /// <summary>The bytes of the table of contents.</summary>
    private const int TableBytes = 100;

    /// <summary>The bytes of a number.</summary>
    private const int NumberBytes = 4;

    /// <summary>The bytes from the start of the extra tag to the delay.</summary>
    private const int DelayOffset = 21;

    /// <summary>The bytes of the extra tag a delay needs.</summary>
    private const int ExtraBytes = 24;

    /// <summary>The offset of the VBRI tag from the start of the frame.</summary>
    private const int VbriAt = 36;

    /// <summary>The offset of the frame count from the start of the VBRI tag.</summary>
    private const int VbriFramesOffset = 14;

    /// <summary>The samples a start skip is made of apart from the decoder delay.</summary>
    private const int StartSkip = 1105;

    /// <summary>The decoder's own delay.</summary>
    private const int DecoderDelay = 529;

    /// <summary>The bytes of a configuration.</summary>
    private const int ConfigurationBytes = 12;

    /// <summary>Checks that Xing and Info tags with every set of fields are read, with their frame count, and with the delay and padding of the encoders that write them.</summary>
    /// <param name="name">The name of the tag.</param>
    /// <param name="flags">The fields the tag has.</param>
    /// <param name="encoder">The encoder named in the extra tag.</param>
    /// <param name="checksum">Whether the frame has a checksum before the tag.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Xing", AllFlags, "LAME", false)]
    [Arguments("Info", AllFlags, "Lavf", false)]
    [Arguments("Info", FramesFlag, "Lavc", true)]
    [Arguments("Xing", 0, "LAME", false)]
    [Arguments("Xing", BytesFlag | TableFlag, "LAME", true)]
    [Arguments("Xing", AllFlags, "OTHR", false)]
    public async Task TryParse_XingTag_IsRead(string name, int flags, string encoder, bool checksum)
    {
        var frame = XingFrame(name, flags, encoder, checksum);
        var parsed = Mp3FrameHeader.TryParse(frame, out var header);
        var found = Mp3StreamTag.TryParse(frame, header, out var tag);
        var known = encoder != "OTHR";

        await Assert.That(parsed).IsTrue();
        await Assert.That(found).IsTrue();
        await Assert.That(tag.Frames).IsEqualTo((flags & FramesFlag) != 0 ? TagFrames : 0);
        await Assert.That(tag.EncoderDelay).IsEqualTo(known ? TagDelay : 0);
        await Assert.That(tag.EncoderPadding).IsEqualTo(known ? TagPadding : 0);
    }

    /// <summary>Checks that an extra tag cut short gives no delay.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryParse_ExtraTagCutShort_GivesNoDelay()
    {
        var frame = XingFrame("Xing", FramesFlag, "LAME", false)[..(TagAt + NumberBytes + NumberBytes + NumberBytes + ExtraBytes - 1)];
        _ = Mp3FrameHeader.TryParse(frame, out var header);

        await Assert.That(Mp3StreamTag.TryParse(frame, header, out var tag)).IsTrue();
        await Assert.That(tag.HasTrim).IsFalse();
    }

    /// <summary>Checks that a VBRI tag gives the frame count, and that a frame with no tag, or a short frame, gives none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryParse_VbriTagAndNoTag_AreTold()
    {
        var vbri = new byte[FrameBytes];
        Header(vbri, false);
        "VBRI"u8.CopyTo(vbri.AsSpan(VbriAt));
        BinaryPrimitives.WriteInt32BigEndian(vbri.AsSpan(VbriAt + VbriFramesOffset), TagFrames);
        _ = Mp3FrameHeader.TryParse(vbri, out var header);
        var plain = new byte[FrameBytes];
        Header(plain, false);
        var cut = plain[..(TagAt + NumberBytes)];

        await Assert.That(Mp3StreamTag.TryParse(vbri, header, out var tag)).IsTrue();
        await Assert.That(tag.Frames).IsEqualTo(TagFrames);
        await Assert.That(Mp3StreamTag.TryParse(plain, header, out _)).IsFalse();
        await Assert.That(Mp3StreamTag.TryParse(cut, header, out _)).IsFalse();
    }

    /// <summary>Checks the tag made from a start skip, and the configuration that carries a tag.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Configuration_RoundTrips_AndStartSkipMakesATag()
    {
        var skipped = Mp3StreamTag.FromStartSkip(StartSkip + DecoderDelay);
        var none = Mp3StreamTag.FromStartSkip(0);
        var tiny = Mp3StreamTag.FromStartSkip(1);
        var configuration = skipped.ToConfiguration();
        var again = Mp3StreamTag.FromConfiguration(configuration);
        var absent = Mp3StreamTag.FromConfiguration(new byte[ConfigurationBytes - 1]);

        await Assert.That(skipped.EncoderDelay).IsEqualTo(StartSkip);
        await Assert.That(none.HasTrim).IsFalse();
        await Assert.That(tiny.EncoderDelay).IsEqualTo(1);
        await Assert.That(again).IsEqualTo(skipped);
        await Assert.That(absent.HasTrim).IsFalse();
    }

    /// <summary>Writes the header of an MPEG 1 layer III stereo frame at 128 kbps and 44.1 kHz.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="checksum">Whether the frame says it has a checksum.</param>
    private static void Header(byte[] frame, bool checksum)
    {
        frame[0] = 0xFF;
        frame[1] = (byte)(checksum ? 0xFA : 0xFB);
        frame[2] = 0x90;
        frame[3] = 0x00;
    }

    /// <summary>Builds a frame with a Xing or Info tag.</summary>
    /// <param name="name">The name of the tag.</param>
    /// <param name="flags">The fields the tag has.</param>
    /// <param name="encoder">The encoder named in the extra tag.</param>
    /// <param name="checksum">Whether the frame has a checksum before the tag.</param>
    /// <returns>The frame.</returns>
    private static byte[] XingFrame(string name, int flags, string encoder, bool checksum)
    {
        var frame = new byte[FrameBytes];
        Header(frame, checksum);
        var at = TagAt + (checksum ? ChecksumBytes : 0);
        Encoding.ASCII.GetBytes(name).CopyTo(frame, at);
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(at + NumberBytes), flags);
        var cursor = at + NumberBytes + NumberBytes;
        if ((flags & FramesFlag) != 0)
        {
            BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(cursor), TagFrames);
            cursor += NumberBytes;
        }

        cursor += (flags & BytesFlag) != 0 ? NumberBytes : 0;
        cursor += (flags & TableFlag) != 0 ? TableBytes : 0;
        cursor += (flags & QualityFlag) != 0 ? NumberBytes : 0;
        Encoding.ASCII.GetBytes(encoder).CopyTo(frame, cursor);
        var packed = Math.Max(TagDelay << 0x0C, 1) | TagPadding;
        frame[cursor + DelayOffset] = (byte)(packed >> 0x10);
        frame[cursor + DelayOffset + 1] = (byte)(packed >> 0x08);
        frame[cursor + DelayOffset + 0x02] = (byte)packed;
        return frame;
    }
}
