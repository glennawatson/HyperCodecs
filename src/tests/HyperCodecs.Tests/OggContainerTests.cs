// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Tests how an Ogg Opus file with many pages is sought and read.</summary>
public sealed class OggContainerTests
{
    /// <summary>The stream number of the Opus stream.</summary>
    private const uint Serial = 11;

    /// <summary>The stream number of a second stream that shares the file.</summary>
    private const uint OtherSerial = 22;

    /// <summary>The number of audio pages.</summary>
    private const int AudioPages = 400;

    /// <summary>The bytes of one audio packet.</summary>
    private const int PacketBytes = 600;

    /// <summary>The granule positions that one page adds, which is 20 milliseconds at 48000 hertz.</summary>
    private const int PageSamples = 960;

    /// <summary>The samples a second.</summary>
    private const double Rate = 48_000D;

    /// <summary>The pre-skip of the stream.</summary>
    private const int PreSkip = 312;

    /// <summary>The bytes of a packet that is longer than a buffer starts with.</summary>
    private const int LongPacketBytes = 70_000;

    /// <summary>The bytes of junk after the last page.</summary>
    private const int JunkBytes = 70_000;

    /// <summary>The pages between pages of the other stream.</summary>
    private const int OtherEvery = 50;

    /// <summary>The seconds that the seek tests go to.</summary>
    private const double SeekSeconds = 4D;

    /// <summary>A time well past the end of the file.</summary>
    private const double PastTheEnd = 1_000D;

    /// <summary>The allowed distance, in seconds, between the seek time and the page that is found.</summary>
    private const double Reach = 0.1;

    /// <summary>The failure when the file does not open.</summary>
    private const string NotRecognized = "The file was not recognized.";

    /// <summary>The number of halves of the file.</summary>
    private const int PageHalves = 2;

    /// <summary>The channels of the stream.</summary>
    private const byte Stereo = 2;

    /// <summary>The page number of the first audio page.</summary>
    private const uint FirstAudioPage = 2;

    /// <summary>The pages that the long packet takes.</summary>
    private const uint LongPacketPages = 2;

    /// <summary>Half a sample, which keeps a seek time from rounding down to the sample before.</summary>
    private const double HalfSample = 0.5;

    /// <summary>A time in the second half of the layout test file.</summary>
    private const double MiddleSeconds = 1.5;

    /// <summary>The audio pages before the middle of the file in the layout test.</summary>
    private const int LayoutPages = 70;

    /// <summary>The pages that the second half of the layout test file has fewer than the first.</summary>
    private const int SeveralPages = 3;

    /// <summary>The bytes of a packet that takes three pages.</summary>
    private const int VeryLongPacketBytes = 140_000;

    /// <summary>The page number offset and granule step of the last page of the continuation test.</summary>
    private const int MiddleOfLastPage = 4;

    /// <summary>The bytes of the Opus identification header.</summary>
    private const int HeadBytes = 19;

    /// <summary>The index of the channel count in the identification header.</summary>
    private const int ChannelsAt = 9;

    /// <summary>The index of the pre-skip in the identification header.</summary>
    private const int PreSkipAt = 10;

    /// <summary>The index of the input rate in the identification header.</summary>
    private const int InputRateAt = 12;

    /// <summary>Checks that seeking in a long file finds a page just before the time, whichever way the bisection goes.</summary>
    /// <param name="seconds">The time to seek to.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    [Test]
    [Arguments(SeekSeconds)]
    [Arguments(0.5)]
    [Arguments(7.5)]
    public async Task Seek_LongFile_FindsAPageBeforeTheTime(double seconds)
    {
        await using var input = new MemoryStream(Stream(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(NotRecognized);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(seconds))).IsTrue();
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsLessThanOrEqualTo(seconds + Reach);
    }

    /// <summary>Checks that seeking past the end of the file leaves nothing to read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    [Test]
    public async Task Seek_PastTheEnd_LeavesNothingToRead()
    {
        await using var input = new MemoryStream(Stream(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(NotRecognized);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(PastTheEnd))).IsTrue();
        await Assert.That(container.ReadPacket(new())).IsFalse();
    }

    /// <summary>Checks that seeking to a page that only continues a packet, with every segment full, skips the packet and reads the next one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    [Test]
    public async Task Seek_PageThatOnlyContinuesAPacket_ReadsTheNextPacket()
    {
        var before = (long)PageSamples + PreSkip;
        List<byte> file = [.. Preamble(0)];
        file.AddRange(OggTestPages.Page(Serial, 0, before, FirstAudioPage, OggTestPages.Body(PacketBytes)));
        file.AddRange(OggTestPages.SplitPacketsWithGranules(Serial, FirstAudioPage + 1, [before + 1, before + PageHalves, before + PageHalves + 1], VeryLongPacketBytes));
        file.AddRange(OggTestPages.Page(Serial, 0, before + MiddleOfLastPage, FirstAudioPage + MiddleOfLastPage, OggTestPages.Body(PacketBytes)));
        await using var input = new MemoryStream([.. file], writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(NotRecognized);
        await Assert.That(container.Seek(TimeSpan.FromSeconds((before + PageHalves + HalfSample - PreSkip) / Rate))).IsTrue();
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Length).IsEqualTo(PacketBytes);
    }

    /// <summary>Checks that seeking past a cut-off capture pattern at the end of the file leaves nothing to read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    [Test]
    public async Task Seek_CapturePatternCutOffAtTheEnd_LeavesNothingToRead()
    {
        await using var input = new MemoryStream([.. Stream(), .. "OggS"u8], writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(NotRecognized);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(PastTheEnd))).IsTrue();
        await Assert.That(container.ReadPacket(new())).IsFalse();
    }

    /// <summary>Checks that seeking steps over capture pattern bytes inside a packet that are not a page.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    [Test]
    public async Task Seek_PacketHoldingTheCapturePattern_StillFindsTheRightPage()
    {
        byte[] decoy = [.. "OggS"u8, .. OggTestPages.Body(PacketBytes)];
        List<byte> file = [.. Preamble(0)];
        var granule = (long)PreSkip;
        for (var page = 0; page < LayoutPages + LayoutPages; page++)
        {
            granule += PageSamples;
            file.AddRange(OggTestPages.Page(Serial, 0, granule, FirstAudioPage + (uint)page, page % SeveralPages == 0 ? decoy : OggTestPages.Body(PacketBytes)));
        }

        await using var input = new MemoryStream([.. file], writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(NotRecognized);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(MiddleSeconds))).IsTrue();
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsLessThanOrEqualTo(MiddleSeconds + Reach);
    }

    /// <summary>Checks that seeking steps over a page of another stream and a page with no granule position where the search for a page lands.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    [Test]
    public async Task Seek_MiddleHasOtherStreamAndUnknownGranule_StillFindsTheRightPage()
    {
        List<byte> file = [.. Preamble(0)];
        var granule = (long)PreSkip;
        for (var page = 0; page < LayoutPages; page++)
        {
            granule += PageSamples;
            file.AddRange(OggTestPages.Page(Serial, 0, granule, FirstAudioPage + (uint)page, OggTestPages.Body(PacketBytes)));
        }

        file.AddRange(OggTestPages.Page(OtherSerial, 0, 1, 0, OggTestPages.Body(PacketBytes)));
        file.AddRange(OggTestPages.Page(Serial, 0, -1, FirstAudioPage + LayoutPages, OggTestPages.Body(PacketBytes)));
        for (var page = 0; page < LayoutPages - SeveralPages; page++)
        {
            granule += PageSamples;
            file.AddRange(OggTestPages.Page(Serial, 0, granule, FirstAudioPage + LayoutPages + 1 + (uint)page, OggTestPages.Body(PacketBytes)));
        }

        await using var input = new MemoryStream([.. file], writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(NotRecognized);
        await Assert.That(container.Seek(TimeSpan.FromSeconds(MiddleSeconds))).IsTrue();
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsLessThanOrEqualTo(MiddleSeconds + Reach);
    }

    /// <summary>Checks that a stream whose pages have no granule position opens with no duration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    [Test]
    public async Task Open_PagesWithoutGranulePositions_HasNoDuration()
    {
        byte[] file = [.. Preamble(-1), .. OggTestPages.Page(Serial, 0, -1, FirstAudioPage, OggTestPages.Body(PacketBytes))];
        await using var input = new MemoryStream(file, writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(NotRecognized);
        await Assert.That(container.Duration).IsEqualTo(TimeSpan.Zero);
    }

    /// <summary>Checks that a packet longer than the first buffer is joined from its pages and the file is read to its end.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    [Test]
    public async Task ReadPacket_PacketLongerThanTheBuffer_IsJoined()
    {
        await using var input = new MemoryStream(Stream(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(NotRecognized);
        var packet = new MediaPacket();
        var longest = 0;
        var count = 0;
        while (container.ReadPacket(packet))
        {
            longest = Math.Max(longest, packet.Length);
            count++;
        }

        await Assert.That(longest).IsEqualTo(LongPacketBytes);
        await Assert.That(count).IsEqualTo(AudioPages + 1);
    }

    /// <summary>Makes the two header pages of an Opus stream.</summary>
    /// <param name="granule">The granule position both pages are given.</param>
    /// <returns>The pages.</returns>
    private static byte[] Preamble(long granule)
    {
        var head = new byte[HeadBytes];
        "OpusHead"u8.CopyTo(head);
        head[sizeof(ulong)] = 1;
        head[ChannelsAt] = Stereo;
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(PreSkipAt), PreSkip);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(InputRateAt), (uint)Rate);
        return [.. OggTestPages.Page(Serial, OggTestPages.First, granule, 0, head), .. OggTestPages.Page(Serial, 0, granule, 1, [.. "OpusTags"u8])];
    }

    /// <summary>Makes an Ogg Opus file with many pages, a second stream, a packet over several pages and junk at the end.</summary>
    /// <returns>The file.</returns>
    private static byte[] Stream()
    {
        List<byte> file = [.. Preamble(0)];
        var sequence = FirstAudioPage;
        for (var page = 0; page < AudioPages; page++)
        {
            if (page == AudioPages / PageHalves)
            {
                file.AddRange(OggTestPages.SplitPackets(Serial, sequence, ((long)PageSamples * page) + PreSkip, LongPacketBytes));
                sequence += LongPacketPages;
            }

            if (page % OtherEvery == 0)
            {
                file.AddRange(OggTestPages.Page(OtherSerial, 0, 1, (uint)page, OggTestPages.Body(PacketBytes)));
            }

            file.AddRange(OggTestPages.Page(Serial, 0, ((long)PageSamples * (page + 1)) + PreSkip, sequence, OggTestPages.Body(PacketBytes)));
            sequence++;
        }

        file.AddRange(OggTestPages.Body(JunkBytes));
        return [.. file];
    }
}
