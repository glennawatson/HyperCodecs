// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Decodes layer III frames that have a valid header and random side information and main data, which reach every window type, table and stereo mode.</summary>
public sealed class Mp3RandomFrameTests
{
    /// <summary>The frames decoded for each header.</summary>
    private const int Frames = 120;

    /// <summary>The bytes at the end of a frame header that hold the sample rate and channel mode.</summary>
    private const int HeaderBytes = 4;

    /// <summary>The version bits of MPEG 1.</summary>
    private const int Mpeg1 = 3;

    /// <summary>The version bits of MPEG 2.</summary>
    private const int Mpeg2 = 2;

    /// <summary>The version bits of MPEG 2.5.</summary>
    private const int Mpeg25 = 0;

    /// <summary>The layer bits of layer III.</summary>
    private const int LayerThree = 1;

    /// <summary>The channel count of stereo.</summary>
    private const int TwoChannels = 2;

    /// <summary>The channel mode of stereo.</summary>
    private const int Stereo = 0;

    /// <summary>The channel mode of joint stereo.</summary>
    private const int Joint = 1;

    /// <summary>The channel mode of two separate channels.</summary>
    private const int Dual = 2;

    /// <summary>The channel mode of one channel.</summary>
    private const int Mono = 3;

    /// <summary>The bitrate index that suits the version and rate.</summary>
    private const int Bitrate = 9;

    /// <summary>The bitrate index of the low rates.</summary>
    private const int LowBitrate = 8;

    /// <summary>The mask of the top bit of the main data start of an MPEG 1 frame.</summary>
    private const byte MainDataTop = 0x7F;

    /// <summary>The offset of the checksum, when there is one.</summary>
    private const int ChecksumLength = 2;

    /// <summary>The sample rate the track says.</summary>
    private const int Hertz = 44_100;

    /// <summary>The seed of the data.</summary>
    private const int Seed = 20_260_101;

    /// <summary>Checks that random frames with each header decode without anything but invalid data failing.</summary>
    /// <param name="version">The version bits.</param>
    /// <param name="bitrate">The bitrate index.</param>
    /// <param name="rate">The sample rate index.</param>
    /// <param name="mode">The channel mode.</param>
    /// <param name="extension">The mode extension.</param>
    /// <param name="checksum">Whether the frames say they have a checksum.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mpeg1, Bitrate, 0, Stereo, 0, false)]
    [Arguments(Mpeg1, Bitrate, 0, Joint, 0, false)]
    [Arguments(Mpeg1, Bitrate, 0, Joint, 1, false)]
    [Arguments(Mpeg1, Bitrate, 0, Joint, 2, false)]
    [Arguments(Mpeg1, Bitrate, 0, Joint, 3, false)]
    [Arguments(Mpeg1, Bitrate, 1, Joint, 3, true)]
    [Arguments(Mpeg1, Bitrate, 2, Joint, 1, false)]
    [Arguments(Mpeg1, Bitrate, 2, Joint, 2, false)]
    [Arguments(Mpeg1, Bitrate, 0, Dual, 0, false)]
    [Arguments(Mpeg1, Bitrate, 1, Mono, 0, false)]
    [Arguments(Mpeg2, LowBitrate, 0, Joint, 1, false)]
    [Arguments(Mpeg2, LowBitrate, 0, Joint, 2, false)]
    [Arguments(Mpeg2, LowBitrate, 0, Joint, 3, false)]
    [Arguments(Mpeg2, LowBitrate, 1, Joint, 3, false)]
    [Arguments(Mpeg2, LowBitrate, 2, Stereo, 0, false)]
    [Arguments(Mpeg2, LowBitrate, 0, Mono, 0, false)]
    [Arguments(Mpeg25, LowBitrate, 0, Joint, 3, false)]
    [Arguments(Mpeg25, LowBitrate, 1, Joint, 1, false)]
    [Arguments(Mpeg25, LowBitrate, 2, Mono, 0, false)]
    public async Task Decode_RandomFrames_DoNotFail(int version, int bitrate, int rate, int mode, int extension, bool checksum)
    {
        var header = Header(version, bitrate, rate, mode, extension, checksum);
        await Assert.That(Mp3FrameHeader.TryParse(header, out _)).IsTrue();
        var track = new MediaTrack(0, MediaTrackKind.Audio, MediaCodec.Mp3, Hertz, mode == Mono ? 1 : TwoChannels, 0, 0, 0, Array.Empty<byte>());
        using var decoder = Required.Value(AudioDecoders.Create(track));
        var output = new PcmBuffer();
        var packet = new MediaPacket();
        var random = new SeededRandom(Seed + (version << 0x0C) + (rate << 0x08) + (mode << 0x04) + extension);
        for (var frame = 0; frame < Frames; frame++)
        {
            var bytes = FrameBytes(header, random);
            bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 0, true));
            decoder.Decode(packet, output);
        }

        await Assert.That(output.Count).IsGreaterThan(0);
    }

    /// <summary>Makes the four bytes of a frame header.</summary>
    /// <param name="version">The version bits.</param>
    /// <param name="bitrate">The bitrate index.</param>
    /// <param name="rate">The sample rate index.</param>
    /// <param name="mode">The channel mode.</param>
    /// <param name="extension">The mode extension.</param>
    /// <param name="checksum">Whether the frame says it has a checksum.</param>
    /// <returns>The header.</returns>
    private static byte[] Header(int version, int bitrate, int rate, int mode, int extension, bool checksum) =>
    [
        0xFF,
        (byte)(0xE0 | (version << 0x03) | (LayerThree << 0x01) | (checksum ? 0 : 1)),
        (byte)((bitrate << 0x04) | (rate << 0x02)),
        (byte)((mode << 0x06) | (extension << 0x04)),
    ];

    /// <summary>Makes a whole frame: the header, then random bytes with the start of the main data at the start of the frame.</summary>
    /// <param name="header">The four bytes of header.</param>
    /// <param name="random">The random numbers.</param>
    /// <returns>The frame.</returns>
    private static byte[] FrameBytes(byte[] header, SeededRandom random)
    {
        _ = Mp3FrameHeader.TryParse(header, out var parsed);
        var frame = new byte[parsed.FrameLength];
        header.CopyTo(frame, 0);
        random.NextBytes(frame.AsSpan(HeaderBytes));
        var side = HeaderBytes + (parsed.HasCyclicRedundancyCheck ? ChecksumLength : 0);
        frame[side] = 0;
        if (parsed.IsMpeg1)
        {
            frame[side + 1] &= MainDataTop;
        }

        return frame;
    }
}
