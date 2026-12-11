// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Checks how the MPEG audio file reader treats layer 1 and 2 streams, free bit rates, tags and damage.</summary>
public sealed class Mp2ElementaryContainerTests
{
    /// <summary>The frames of the streams the tests build.</summary>
    private const int FrameCount = 8;

    /// <summary>The bit rate code of 256 kilobits a second in layer 2.</summary>
    private const int Code256 = 12;

    /// <summary>The bytes of a layer 2 frame of 256 kilobits a second at 44.1 kHz, without padding.</summary>
    private const int UnpaddedLength = 835;

    /// <summary>The bytes of an ID3v2 header and footer.</summary>
    private const int Id3Length = 10;

    /// <summary>The index of the flags byte of an ID3v2 header.</summary>
    private const int Id3FlagsIndex = 5;

    /// <summary>The flag of an ID3v2 footer.</summary>
    private const byte Id3FooterFlag = 0x10;

    /// <summary>The bytes of the damage between frames.</summary>
    private const int GarbageLength = 100;

    /// <summary>The number of layer 2.</summary>
    private const int LayerTwo = 2;

    /// <summary>The parts a stream is split into where damage is put in the middle.</summary>
    private const int Halves = 2;

    /// <summary>The seed of the frames.</summary>
    private const int Seed = 77;

    /// <summary>The frames at the start of a free format stream that are cut off to make the search for a length fail.</summary>
    private const int CutFrameLength = 40;

    /// <summary>The seconds to seek to, in the middle of the stream.</summary>
    private const double SeekSeconds = 0.1;

    /// <summary>The samples for each channel of a layer 2 frame.</summary>
    private const double SamplesPerFrame = 1_152;

    /// <summary>The samples a second of the frames.</summary>
    private const double SampleRate = 44_100;

    /// <summary>Checks that a free format stream opens, reads every frame whole, and seeks.</summary>
    /// <param name="isPadded">Whether the frames have their padding slot.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FreeFormat_Opens_ReadsAndSeeks(bool isPadded)
    {
        var frames = Frames(FrameCount, 0, isPadded, UnpaddedLength);
        using var container = MediaContainers.Open(new MemoryStream([.. frames.SelectMany(static frame => frame)]));
        var packet = new MediaPacket();
        var count = 0;
        while (Required.Value(container).ReadPacket(packet))
        {
            count++;
        }

        await Assert.That(container.Tracks[0].Codec).IsEqualTo(MediaCodec.Mp2);
        await Assert.That(count).IsEqualTo(FrameCount);
        await Assert.That(container.Seek(container.Duration)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsGreaterThan(0D);
    }

    /// <summary>Checks that a free format stream decodes to the sound of the same frames with their bit rate in the header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FreeFormat_Decodes_LikeTheSameFramesWithTheirRate()
    {
        var free = Frames(FrameCount, 0, false, UnpaddedLength);
        var rated = Frames(FrameCount, Code256, false, 0);
        using var freeContainer = MediaContainers.Open(new MemoryStream([.. free.SelectMany(static frame => frame)]));
        using var ratedContainer = MediaContainers.Open(new MemoryStream([.. rated.SelectMany(static frame => frame)]));

        var decodedFree = AudioTestFiles.Decode(Required.Value(freeContainer), CancellationToken.None);
        var decodedRated = AudioTestFiles.Decode(Required.Value(ratedContainer), CancellationToken.None);

        await Assert.That(decodedFree.Samples.SequenceEqual(decodedRated.Samples)).IsTrue();
        await Assert.That(decodedFree.Count).IsGreaterThan(0);
    }

    /// <summary>Checks that the duration of a stream is the frames it holds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Duration_IsTheFramesOfTheStream()
    {
        var frames = Frames(FrameCount, Code256, false, 0);
        using var container = MediaContainers.Open(new MemoryStream([.. frames.SelectMany(static frame => frame)]));

        await Assert.That(Required.Value(container).Duration.TotalSeconds).IsGreaterThan(0D);
        await Assert.That(container.Duration.TotalSeconds).IsLessThanOrEqualTo(FrameCount * SamplesPerFrame / SampleRate);
    }

    /// <summary>Checks that a stream with an ID3v2 tag that has a footer opens after it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_TagWithFooter_SkipsTheTag()
    {
        var tag = new byte[Id3Length + Id3Length];
        "ID3"u8.CopyTo(tag);
        tag[Id3FlagsIndex] = Id3FooterFlag;
        var frames = Frames(FrameCount, Code256, false, 0);
        using var container = MediaContainers.Open(new MemoryStream([.. tag, .. frames.SelectMany(static frame => frame)]));

        await Assert.That(container).IsNotNull();
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(MediaCodec.Mp2);
    }

    /// <summary>Checks that the reader reads the frames before damage, passes over the damage, and ends at the end of the data.</summary>
    /// <param name="garbageAtEnd">Whether the damage is at the end instead of the middle.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ReadPacket_Damage_IsPassedOver(bool garbageAtEnd)
    {
        var frames = Frames(FrameCount, Code256, false, 0);
        var garbage = new byte[GarbageLength];
        const int half = FrameCount / Halves;
        var data = garbageAtEnd
            ? [.. frames.SelectMany(static frame => frame), .. garbage]
            : (byte[])[.. frames.Take(half).SelectMany(static frame => frame), .. garbage, .. frames.Skip(half).SelectMany(static frame => frame)];
        using var container = MediaContainers.Open(new MemoryStream(data));
        var packet = new MediaPacket();
        var count = 0;
        while (Required.Value(container).ReadPacket(packet))
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(FrameCount);
    }

    /// <summary>Checks that a free format stream with no second header cannot be opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_FreeFormatWithNoSecondHeader_IsNotOpened()
    {
        var frame = Frames(1, 0, false, UnpaddedLength)[0];

        await Assert.That(MediaContainers.Open(new MemoryStream(frame[..CutFrameLength]))).IsNull();
    }

    /// <summary>Checks that a stream that holds a layer 3 info frame and nothing after it is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_InformationFrameWithNoSoundAfterIt_IsNotOpened()
    {
        var file = await File.ReadAllBytesAsync(AudioTestFiles.PathOf("vbr-44100.mp3"));
        var start = 0;
        while (!(file[start] == 0xFF && Mp3FrameHeader.TryParse(file.AsSpan(start), out _)))
        {
            start++;
        }

        _ = Mp3FrameHeader.TryParse(file.AsSpan(start), out var header);
        var information = file.AsSpan(start, header.FrameLength).ToArray();

        await Assert.That(MediaContainers.Open(new MemoryStream(information))).IsNull();
    }

    /// <summary>Builds the layer 2 frames that make up a stream.</summary>
    /// <param name="count">The frames.</param>
    /// <param name="bitRateIndex">The bit rate code, where 0 is free format.</param>
    /// <param name="isPadded">Whether the frames have their padding slot.</param>
    /// <param name="unpaddedLength">The bytes of a free format frame without padding.</param>
    /// <returns>One array of bytes for each frame, in order.</returns>
    private static List<byte[]> Frames(int count, int bitRateIndex, bool isPadded, int unpaddedLength) =>
        [.. Enumerable.Range(0, count).Select(index =>
        {
            var specification = new Mp2TestFrameSpecification(LayerTwo, MpegVersion.Mpeg1, 0, bitRateIndex, 0, 0, false, isPadded, 0, Seed + index);
            return bitRateIndex == 0 ? Mp2TestFrames.Build(specification, unpaddedLength) : Mp2TestFrames.Build(specification);
        })];
}
