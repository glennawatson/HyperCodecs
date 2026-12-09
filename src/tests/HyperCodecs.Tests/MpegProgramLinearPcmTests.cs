// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegProgram;
using static HyperCodecs.Tests.MpegProgramTestStreams;

namespace HyperCodecs.Tests;

/// <summary>Checks how the program stream reader handles linear PCM in private stream 1.</summary>
public sealed class MpegProgramLinearPcmTests
{
    /// <summary>The 90 kHz ticks the test streams start at.</summary>
    private const long FirstTicks = 126_000;

    /// <summary>The ticks of a second.</summary>
    private const double TicksPerSecond = 90_000;

    /// <summary>The period of the 33-bit clock.</summary>
    private const long ClockPeriod = 1L << 33;

    /// <summary>The largest difference allowed between two times.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The bytes of 5 milliseconds of 16-bit mono sound at 48 kHz.</summary>
    private const int FiveMilliseconds = 480;

    /// <summary>The seconds in 5 milliseconds.</summary>
    private const double FiveMillisecondSeconds = 0.005;

    /// <summary>The format byte of 16-bit samples at 96 kHz in two channels.</summary>
    private const byte Stereo16Bit96000 = 0x11;

    /// <summary>The format byte of 20-bit samples at 48 kHz in one channel.</summary>
    private const byte Mono20Bit = 0x40;

    /// <summary>The format byte with the reserved quantization.</summary>
    private const byte ReservedQuantization = 0xC0;

    /// <summary>The format byte with a reserved sample rate.</summary>
    private const byte ReservedRate = 0x20;

    /// <summary>The bytes of a stereo sample of 16 bits.</summary>
    private const int StereoBlock = 4;

    /// <summary>The sample rate of the 48 kHz formats.</summary>
    private const int Rate48000 = 48_000;

    /// <summary>The sample rate of the 96 kHz format.</summary>
    private const int Rate96000 = 96_000;

    /// <summary>The bits in a sample of 16-bit sound.</summary>
    private const int SixteenBits = 16;

    /// <summary>The bits in a sample of 20-bit sound.</summary>
    private const int TwentyBits = 20;

    /// <summary>The bits in a sample of 24-bit sound.</summary>
    private const int TwentyFourBits = 24;

    /// <summary>The channels of stereo, and the number of tracks the two-track test makes.</summary>
    private const int Stereo = 2;

    /// <summary>The channels of the widest format.</summary>
    private const int EightChannels = 8;

    /// <summary>The format byte of 24-bit samples at 48 kHz in eight channels.</summary>
    private const byte EightChannel24Bit = 0x87;

    /// <summary>The ticks of the gap across the clock's wrap.</summary>
    private const long WrapGapTicks = 450;

    /// <summary>Gets the bytes of 1 to 5 after the swap of each whole pair.</summary>
    private static ReadOnlySpan<byte> Swapped => [0x02, 0x01, 0x04, 0x03, 0x05];

    /// <summary>Checks that 16-bit samples come out little-endian, with the format of the track and the time of each packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MonoSamples_AreSwappedAndTimed()
    {
        var samples = Samples(FiveMilliseconds);
        var file = Join(
            Pack(),
            PacketizedElementaryStream(PrivateStream1, FirstTicks, LinearPcm(Mono16Bit48000, samples)),
            PacketizedElementaryStream(PrivateStream1, null, LinearPcm(Mono16Bit48000, samples)),
            End());
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(file)));
        await Assert.That(container.Tracks.Count).IsEqualTo(1);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Pcm);
        await Assert.That(container.Tracks[0].SampleRate).IsEqualTo(Rate48000);
        await Assert.That(container.Tracks[0].Channels).IsEqualTo(1);
        await Assert.That(container.Tracks[0].BitsPerSample).IsEqualTo(SixteenBits);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Length).IsEqualTo(FiveMilliseconds);
        await Assert.That(packet.Data[0]).IsEqualTo(samples[1]);
        await Assert.That(packet.Data[1]).IsEqualTo(samples[0]);
        await Assert.That(packet.Time).IsEqualTo(0.0).Within(Tolerance);
        await Assert.That(packet.Duration).IsEqualTo(FiveMillisecondSeconds).Within(Tolerance);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(FiveMillisecondSeconds).Within(Tolerance);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks 96 kHz stereo, and that the bytes of a packet that do not fill a stereo sample are left out.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_StereoSamples_DropTheBytesOfAPartialSample()
    {
        var samples = Samples(StereoBlock + StereoBlock - 1);
        var file = Join(Pack(), PacketizedElementaryStream(PrivateStream1, FirstTicks, LinearPcm(Stereo16Bit96000, samples)), End());
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(file)));
        await Assert.That(container.Tracks[0].SampleRate).IsEqualTo(Rate96000);
        await Assert.That(container.Tracks[0].Channels).IsEqualTo(Stereo);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Length).IsEqualTo(StereoBlock);
    }

    /// <summary>Checks that a stream that stamps packets across the wrap of the 33-bit clock goes on forward.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ClockWrap_GoesOnForward()
    {
        var samples = Samples(FiveMilliseconds);
        var file = Join(
            Pack(),
            PacketizedElementaryStream(PrivateStream1, ClockPeriod - WrapGapTicks, LinearPcm(Mono16Bit48000, samples)),
            PacketizedElementaryStream(PrivateStream1, WrapGapTicks, LinearPcm(Mono16Bit48000, samples)),
            End());
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(file)));
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo((WrapGapTicks + WrapGapTicks) / TicksPerSecond).Within(Tolerance);
    }

    /// <summary>Checks that quantizations and rates this library does not read, and headers that are cut short, give no track.</summary>
    /// <param name="kind">Which payload.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("20-bit")]
    [Arguments("reserved quantization")]
    [Arguments("reserved rate")]
    [Arguments("short header")]
    [Arguments("other sub-stream")]
    public async Task TryOpen_UnreadableLinearPcm_IsNull(string kind)
    {
        var samples = Samples(FiveMilliseconds);
        var payload = kind switch
        {
            "20-bit" => LinearPcm(Mono20Bit, samples),
            "reserved quantization" => LinearPcm(ReservedQuantization, samples),
            "reserved rate" => LinearPcm(ReservedRate, samples),
            "short header" => [LinearPcmSubStream, 0x00, 0x00],
            _ => [0xA8, 0x00, 0x00, 0x00, 0x00, Mono16Bit48000, 0x00, .. samples],
        };
        await Assert.That(MediaContainers.Open(new MemoryStream(Join(Pack(), PacketizedElementaryStream(PrivateStream1, FirstTicks, payload), End())))).IsNull();
    }

    /// <summary>Checks that a packet whose format differs from the track's, and one with less than a sample, add no packets.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PacketsOfAnotherFormatOrWithoutASample_AreDropped()
    {
        var samples = Samples(FiveMilliseconds);
        var file = Join(
            Pack(),
            PacketizedElementaryStream(PrivateStream1, FirstTicks, LinearPcm(Mono16Bit48000, samples)),
            PacketizedElementaryStream(PrivateStream1, FirstTicks, LinearPcm(Stereo16Bit96000, samples)),
            PacketizedElementaryStream(PrivateStream1, FirstTicks, LinearPcm(Mono16Bit48000, [0x01])),
            PacketizedElementaryStream(PrivateStream1, FirstTicks, LinearPcm(Mono16Bit48000, [])),
            End());
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(file)));
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks that two linear PCM sub-streams make two tracks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TwoSubStreams_MakeTwoTracks()
    {
        var samples = Samples(FiveMilliseconds);
        var second = LinearPcm(Mono16Bit48000, samples);
        second[0] = LinearPcmSubStream + 1;
        var file = Join(Pack(), PacketizedElementaryStream(PrivateStream1, FirstTicks, LinearPcm(Mono16Bit48000, samples)), PacketizedElementaryStream(PrivateStream1, FirstTicks, second), End());
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(file)));
        await Assert.That(container.Tracks.Count).IsEqualTo(Stereo);
    }

    /// <summary>Checks the format reader on its codes.</summary>
    /// <param name="format">The format byte.</param>
    /// <param name="bits">The bits in a sample, or 0 when the header is invalid.</param>
    /// <param name="rate">The sample rate.</param>
    /// <param name="channels">The channels.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mono16Bit48000, SixteenBits, Rate48000, 1)]
    [Arguments(Stereo16Bit96000, SixteenBits, Rate96000, Stereo)]
    [Arguments(Mono20Bit, TwentyBits, Rate48000, 1)]
    [Arguments(EightChannel24Bit, TwentyFourBits, Rate48000, EightChannels)]
    [Arguments(ReservedQuantization, 0, 0, 0)]
    [Arguments(ReservedRate, 0, 0, 0)]
    public async Task TryRead_FormatByte_GivesTheFormat(byte format, int bits, int rate, int channels)
    {
        var header = LinearPcm(format, []);
        var read = MpegProgramLinearPcmFormat.TryRead(header, out var result);
        await Assert.That(read).IsEqualTo(bits != 0);
        await Assert.That(result).IsEqualTo(new(bits, rate, channels));
    }

    /// <summary>Checks that a header shorter than the format needs is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_ShortHeader_IsRefused()
    {
        await Assert.That(MpegProgramLinearPcmFormat.TryRead(new byte[LinearPcmHeaderLength - 1], out var result)).IsFalse();
        await Assert.That(result).IsEqualTo(default(MpegProgramLinearPcmFormat));
    }

    /// <summary>Checks that the swap turns each whole pair and leaves a last odd byte.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SwapToLittleEndian_OddLength_LeavesTheLastByte()
    {
        byte[] bytes = [0x01, 0x02, 0x03, 0x04, 0x05];
        MpegProgramLinearPcmTrack.SwapToLittleEndian(bytes);
        await Assert.That(bytes.AsSpan().SequenceEqual(Swapped)).IsTrue();
    }

    /// <summary>Makes sample bytes.</summary>
    /// <param name="length">The bytes.</param>
    /// <returns>Bytes that count up from 0, so a swap can be seen.</returns>
    private static byte[] Samples(int length) => [.. Enumerable.Range(0, length).Select(static index => (byte)index)];
}
