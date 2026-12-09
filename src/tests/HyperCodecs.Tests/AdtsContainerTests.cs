// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Aac;
using HyperCodecs.Containers;
using static HyperCodecs.Tests.AacFrames;

namespace HyperCodecs.Tests;

/// <summary>Checks how a raw ADTS file is found and read: tags, protected frames, seeking and files that are cut or change.</summary>
public sealed class AdtsContainerTests
{
    /// <summary>The frames of a plain test file.</summary>
    private const int Frames = 5;

    /// <summary>The sample rate index of 44.1 kHz.</summary>
    private const int Rate44100 = 4;

    /// <summary>The sample rate index of 48 kHz.</summary>
    private const int Rate48000 = 3;

    /// <summary>The sample rate of 44.1 kHz.</summary>
    private const int Hertz = 44_100;

    /// <summary>The samples of one frame.</summary>
    private const int FrameSamples = 1024;

    /// <summary>The bytes of a header without a checksum.</summary>
    private const int HeaderBytes = 7;

    /// <summary>The bytes of a checksum.</summary>
    private const int ChecksumBytes = 2;

    /// <summary>The bytes of an ID3 tag header.</summary>
    private const int TagHeader = 10;

    /// <summary>The bytes of an ID3 tag after its header.</summary>
    private const int TagBytes = 20;

    /// <summary>The index of the last byte of the size in an ID3 tag header.</summary>
    private const int TagSizeIndex = 9;

    /// <summary>The first byte of every ADTS header.</summary>
    private const byte Sync = 0xFF;

    /// <summary>The second byte of a header with no checksum.</summary>
    private const byte NoChecksum = 0xF1;

    /// <summary>The second byte of a header with a checksum.</summary>
    private const byte WithChecksum = 0xF0;

    /// <summary>The object type bits of low complexity, in place.</summary>
    private const int LowComplexityBits = 0x40;

    /// <summary>The bits of the fullness field and the start of the seventh byte, which an encoder sets.</summary>
    private const byte FullnessBits = 0x1F;

    /// <summary>The seventh byte: one raw block.</summary>
    private const byte OneBlock = 0xFC;

    /// <summary>The mask that clears the top bits of the length.</summary>
    private const byte ClearLengthHigh = 0xFC;

    /// <summary>The mask that clears the low bits of the length.</summary>
    private const byte ClearLengthLow = 0x1F;

    /// <summary>The channel count of a mono file.</summary>
    private const int Mono = 1;

    /// <summary>The bytes of a stream that is shorter than an ID3 tag header.</summary>
    private const int ShortStream = 5;

    /// <summary>The most frames the listing test allows.</summary>
    private const int LimitedFrames = 2;

    /// <summary>The allowed error of a time, in seconds.</summary>
    private const double Tolerance = 1E-6;

    /// <summary>The index of the third frame.</summary>
    private const int ThirdIndex = 2;

    /// <summary>The seconds a seek goes to, which is the third frame.</summary>
    private const double ThirdFrame = (ThirdIndex + 0.5) * FrameSamples / Hertz;

    /// <summary>The seconds a seek goes to that is before the start.</summary>
    private const double BeforeStart = -1;

    /// <summary>The seconds a seek goes to that is after the end.</summary>
    private const double AfterEnd = 1000;

    /// <summary>Checks that every frame of a file is read, and that seeking clamps to the file and reads from the frame it names.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_AfterSeeks_ReadsFromTheNamedFrame()
    {
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(AdtsFile(Frames, Rate44100, Mono, false))));
        var packet = new MediaPacket();
        var count = 0;
        while (container.ReadPacket(packet))
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(Frames);
        await Assert.That(container.Duration.TotalSeconds).IsEqualTo((double)Frames * FrameSamples / Hertz).Within(Tolerance);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(ThirdFrame))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo((double)ThirdIndex * FrameSamples / Hertz).Within(Tolerance);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(BeforeStart))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0D);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(AfterEnd))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks that frames with a checksum are read with their checksum left out.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_ProtectedFrames_LeaveOutTheChecksum()
    {
        using var plain = Required.Value(MediaContainers.Open(new MemoryStream(AdtsFile(Frames, Rate44100, Mono, false))));
        using var protectedFile = Required.Value(MediaContainers.Open(new MemoryStream(AdtsFile(Frames, Rate44100, Mono, true))));
        var first = new MediaPacket();
        var second = new MediaPacket();

        await Assert.That(plain.ReadPacket(first)).IsTrue();
        await Assert.That(protectedFile.ReadPacket(second)).IsTrue();
        await Assert.That(second.Data.SequenceEqual(first.Data)).IsTrue();
    }

    /// <summary>Checks that a tag in front of the frames is skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_TagInFront_IsSkipped()
    {
        var tag = new byte[TagHeader + TagBytes];
        tag[0] = (byte)'I';
        tag[1] = (byte)'D';
        tag[2] = (byte)'3';
        tag[TagSizeIndex] = TagBytes;
        var file = Join(tag, AdtsFile(Frames, Rate44100, Mono, false));
        await Assert.That(CountPackets(file)).IsEqualTo(Frames);
    }

    /// <summary>Checks that a file whose frames change rate stops at the change, and is not a file when too few frames come first.</summary>
    /// <param name="before">The frames before the change.</param>
    /// <param name="expected">The frames read, or -1 when the file is not opened.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3, 3)]
    [Arguments(2, -1)]
    public async Task Open_RateChange_EndsTheFrames(int before, int expected)
    {
        var file = Join(AdtsFile(before, Rate44100, Mono, false), AdtsFile(Frames, Rate48000, Mono, false));
        await Assert.That(CountPackets(file)).IsEqualTo(expected);
    }

    /// <summary>Checks that a last frame cut short is left out.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_LastFrameCutShort_IsLeftOut()
    {
        var file = AdtsFile(Frames, Rate44100, Mono, false);
        await Assert.That(CountPackets(file[..^1])).IsEqualTo(Frames - 1);
    }

    /// <summary>Checks that a frame that says it is shorter than its header ends the frames.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_FrameShorterThanItsHeader_EndsTheFrames()
    {
        var file = AdtsFile(Frames, Rate44100, Mono, false);
        var thirdFrame = file.Length / Frames * ThirdIndex;
        file[thirdFrame + 0x03] &= ClearLengthHigh;
        file[thirdFrame + 0x04] = 0;
        file[thirdFrame + 0x05] &= ClearLengthLow;
        await Assert.That(CountPackets(file)).IsEqualTo(-1);
    }

    /// <summary>Checks that a file whose first frame names a reserved rate or no channels is not opened.</summary>
    /// <param name="rateIndex">The sample rate index.</param>
    /// <param name="channels">The channel configuration.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(13, Mono)]
    [Arguments(Rate44100, 0)]
    public async Task Open_ReservedRateOrNoChannels_IsNotOpened(int rateIndex, int channels) =>
        await Assert.That(CountPackets(AdtsFile(Frames, rateIndex, channels, false))).IsEqualTo(-1);

    /// <summary>Checks that a block count other than one, which this reader does not play, ends the frames.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_MoreThanOneBlock_IsNotOpened()
    {
        var file = AdtsFile(Frames, Rate44100, Mono, false);
        for (var offset = 0; offset < file.Length; offset += file.Length / Frames)
        {
            file[offset + HeaderBytes - 1] |= 1;
        }

        await Assert.That(CountPackets(file)).IsEqualTo(-1);
    }

    /// <summary>Checks that a stream shorter than an ID3 header is not opened and is left where it was.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_StreamShorterThanATagHeader_IsNotOpened()
    {
        await using var stream = new MemoryStream(new byte[ShortStream]);
        await Assert.That(AdtsContainer.TryOpen(stream)).IsNull();
        await Assert.That(stream.Position).IsEqualTo(0L);
    }

    /// <summary>Checks that no more than the most frames asked for are listed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ListFrames_AtTheMaximum_StopsListing()
    {
        await using var stream = new MemoryStream(AdtsFile(Frames, Rate44100, Mono, false));
        var window = new FileWindow(stream);
        var offsets = new List<long>();

        await Assert.That(AdtsContainer.ListFrames(window, 0, offsets, LimitedFrames)).IsTrue();
        await Assert.That(offsets.Count).IsEqualTo(LimitedFrames);
        window.Release();
    }

    /// <summary>Opens bytes as a file and reads every packet.</summary>
    /// <param name="file">The bytes.</param>
    /// <returns>The packets read, or -1 when the file is not opened.</returns>
    private static int CountPackets(byte[] file)
    {
        using var container = MediaContainers.Open(new MemoryStream(file));
        if (container is null)
        {
            return -1;
        }

        var packet = new MediaPacket();
        var count = 0;
        while (container.ReadPacket(packet))
        {
            count++;
        }

        return count;
    }

    /// <summary>Joins two arrays.</summary>
    /// <param name="first">The first.</param>
    /// <param name="second">The second.</param>
    /// <returns>The bytes of both.</returns>
    private static byte[] Join(byte[] first, byte[] second) => [.. first, .. second];

    /// <summary>Makes a file of ADTS frames that each hold one silent mono frame.</summary>
    /// <param name="count">The frames.</param>
    /// <param name="rateIndex">The sample rate index.</param>
    /// <param name="channels">The channel configuration.</param>
    /// <param name="checksum">Whether each header has a checksum.</param>
    /// <returns>The bytes.</returns>
    private static byte[] AdtsFile(int count, int rateIndex, int channels, bool checksum)
    {
        var payload = Frame(static writer => Single(writer, SingleElement, new()));
        var header = checksum ? HeaderBytes + ChecksumBytes : HeaderBytes;
        var length = header + payload.Length;
        var file = new List<byte>();
        for (var frame = 0; frame < count; frame++)
        {
            file.Add(Sync);
            file.Add(checksum ? WithChecksum : NoChecksum);
            file.Add((byte)(LowComplexityBits | (rateIndex << 0x02) | (channels >> 0x02)));
            file.Add((byte)(((channels & 0x03) << 0x06) | (length >> 0x0B)));
            file.Add((byte)(length >> 0x03));
            file.Add((byte)(((length & 0x07) << 0x05) | FullnessBits));
            file.Add(OneBlock);
            if (checksum)
            {
                file.AddRange(new byte[ChecksumBytes]);
            }

            file.AddRange(payload);
        }

        return [.. file];
    }
}
