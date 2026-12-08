// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.FlacContainerFiles;

namespace HyperCodecs.Tests;

/// <summary>Checks how the FLAC container finds its frames: tags, seek tables, seeking by halving, damage between frames and cut-off files.</summary>
public sealed class FlacContainerTests
{
    /// <summary>The frames of a file with a few blocks.</summary>
    private const int ShortFrames = 14_000;

    /// <summary>The frames of a file that is longer than the container's read size.</summary>
    private const int LongFrames = 400_000;

    /// <summary>The index of the third frame, which is also the number of blocks before it.</summary>
    private const int Third = 2;

    /// <summary>The parts a file is split into to find its middle.</summary>
    private const int Halves = 2;

    /// <summary>The share of a file that a seek to near its end goes to.</summary>
    private const double NearEnd = 0.9;

    /// <summary>The factor that puts a seek far past the end.</summary>
    private const double PastEnd = 10;

    /// <summary>The most frames a cut at the end of a file can lose.</summary>
    private const int LostFrames = 2;

    /// <summary>The bytes of junk that is longer than the rest of a long file.</summary>
    private const int MuchJunk = 3_000_000;

    /// <summary>How far into a frame the byte is that damages it.</summary>
    private const int DamageOffset = 20;

    /// <summary>The bytes of a tag.</summary>
    private const int TagBytes = 37;

    /// <summary>The bytes of junk between frames.</summary>
    private const int JunkBytes = 300;

    /// <summary>The bytes of junk that is longer than the container's buffer.</summary>
    private const int LongJunkBytes = 300_000;

    /// <summary>The block size of the encoder.</summary>
    private const int BlockSize = 4096;

    /// <summary>The sample rate of the files.</summary>
    private const double Rate = 44_100;

    /// <summary>The most bytes at the end of a file that are cut off one at a time.</summary>
    private const int TailBytes = 400;

    /// <summary>The bytes of the metadata that are cut off one at a time.</summary>
    private const int MetadataBytes = 50;

    /// <summary>The bytes of a seek table block's extra data that is not a whole point.</summary>
    private const int PartialPoint = 5;

    /// <summary>The type byte of a last padding block.</summary>
    private const byte LastPadding = 0x81;

    /// <summary>The mask that clears the flag of the last block.</summary>
    private const byte NotLast = 0x7F;

    /// <summary>The bytes of the marker.</summary>
    private const int MarkerLength = 4;

    /// <summary>Checks that a tag in front of the file is skipped.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_TagInFront_ReadsTheSameFrames(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        await Assert.That(CountPackets(WithTag(file, TagBytes))).IsEqualTo(CountPackets(file));
    }

    /// <summary>Checks that a file that ends inside a tag is not opened.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_TagLongerThanTheFile_IsNotOpened(CancellationToken cancellationToken)
    {
        var file = WithTag(Encode(ShortFrames, cancellationToken), TagBytes);
        await Assert.That(CountPackets(file.AsSpan(0, TagBytes).ToArray())).IsEqualTo(-1);
    }

    /// <summary>Checks that a file with the end of its metadata cut off is not opened.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_MetadataCutOff_IsNotOpened(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        for (var length = 0; length < InformationEnd; length++)
        {
            await Assert.That(CountPackets(file.AsSpan(0, length).ToArray())).IsEqualTo(-1);
        }
    }

    /// <summary>Checks that a file whose metadata has no stream information is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_NoStreamInformation_IsNotOpened()
    {
        byte[] file = [(byte)'f', (byte)'L', (byte)'a', (byte)'C', LastPadding, 0, 0, 0];
        await Assert.That(CountPackets(file)).IsEqualTo(-1);
    }

    /// <summary>Checks that a second stream information block is ignored.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SecondStreamInformation_IsIgnored(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        var again = file.AsSpan(MarkerLength, InformationEnd - MarkerLength).ToArray();
        var doubled = Insert(file, InformationEnd, again);
        doubled[MarkerLength] &= NotLast;
        await Assert.That(CountPackets(doubled)).IsEqualTo(CountPackets(file));
    }

    /// <summary>Checks that other metadata blocks are skipped.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_PaddingBlock_IsSkipped(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        var padded = Insert(file, InformationEnd, [LastPadding, 0, 0, 1, 0]);
        padded[MarkerLength] &= NotLast;
        await Assert.That(CountPackets(padded)).IsEqualTo(CountPackets(file));
    }

    /// <summary>Checks that a file without a sample count has no duration.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_NoSampleCount_HasNoDuration(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        using var known = Required.Value(Open(file));
        using var unknown = Required.Value(Open(WithoutTotal(file)));
        await Assert.That(known.Duration).IsGreaterThan(TimeSpan.Zero);
        await Assert.That(unknown.Duration).IsEqualTo(TimeSpan.Zero);
    }

    /// <summary>Checks that seeking with a seek table lands on the last point not after the target.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_WithSeekTable_LandsOnThePoint(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        var offsets = FrameOffsets(file);
        var times = FrameTimes(file);
        var points = new List<(ulong, ulong)> { (0, 0), (ulong.MaxValue, 0), (BlockSize, (ulong)(offsets[1] - InformationEnd)), (BlockSize * Third, (ulong)(offsets[Third] - InformationEnd)) };
        using var container = Required.Value(Open(WithSeekTable(file, points, PartialPoint)));
        var packet = new MediaPacket();
        await Assert.That(container.Seek(TimeSpan.FromSeconds((BlockSize + 1) / Rate))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(times[1]);

        await Assert.That(container.Seek(TimeSpan.Zero)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(times[0]);
    }

    /// <summary>Checks that a seek table whose first point is after the target starts at the first frame.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_BeforeTheFirstPoint_StartsAtTheFirstFrame(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        var offsets = FrameOffsets(file);
        var points = new List<(ulong, ulong)> { (BlockSize * Third, (ulong)(offsets[Third] - InformationEnd)) };
        using var container = Required.Value(Open(WithSeekTable(file, points, 0)));
        var packet = new MediaPacket();
        await Assert.That(container.Seek(TimeSpan.FromSeconds(1 / Rate))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0D);
    }

    /// <summary>Checks that seeking in a long file with no seek table lands at or before the target, near it.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_WithoutSeekTable_HalvesTheFile(CancellationToken cancellationToken)
    {
        var file = Encode(LongFrames, cancellationToken);
        var times = FrameTimes(file);
        using var container = Required.Value(Open(file));
        var packet = new MediaPacket();
        foreach (var target in new[] { times[^1] / Halves, times[^1] * NearEnd, 0D, times[^1] * PastEnd })
        {
            await Assert.That(container.Seek(TimeSpan.FromSeconds(target))).IsTrue();
            await Assert.That(container.ReadPacket(packet)).IsTrue();
            await Assert.That(packet.Time).IsLessThanOrEqualTo(target);
            await Assert.That(packet.Time).IsGreaterThanOrEqualTo(0D);
        }

        await Assert.That(container.Seek(TimeSpan.FromSeconds(times[^1] / Halves))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsGreaterThan(0D);
    }

    /// <summary>Checks that seeking in a long file whose second half is junk still finds a frame.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_IntoJunk_FallsBackToEarlierFrames(CancellationToken cancellationToken)
    {
        var file = Encode(LongFrames, cancellationToken);
        var offsets = FrameOffsets(file);
        var junked = Insert(file, offsets[^1], Junk(LongJunkBytes));
        using var container = Required.Value(Open(junked));
        var packet = new MediaPacket();
        await Assert.That(container.Seek(TimeSpan.FromSeconds(LongFrames / Rate))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsLessThanOrEqualTo(LongFrames / Rate);
    }

    /// <summary>Checks that seeking in a file that is mostly junk, or whose frames are all damaged, still gives a frame or the start without throwing.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_IntoJunkOrDamagedFrames_DoesNotThrow(CancellationToken cancellationToken)
    {
        var file = Encode(LongFrames, cancellationToken);
        var offsets = FrameOffsets(file);
        var mostlyJunk = Insert(file, file.Length, Junk(MuchJunk));
        using (var container = Required.Value(Open(mostlyJunk)))
        {
            await Assert.That(container.Seek(TimeSpan.FromSeconds(LongFrames / Rate))).IsTrue();
        }

        var damaged = file.ToArray();
        foreach (var offset in offsets)
        {
            damaged[offset + DamageOffset] ^= 0xFF;
        }

        using var all = Required.Value(Open(damaged));
        var packet = new MediaPacket();
        await Assert.That(all.Seek(TimeSpan.FromSeconds(LongFrames / Rate))).IsTrue();
        await Assert.That(all.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks that junk between frames is skipped and the frames after it are read.</summary>
    /// <param name="length">The bytes of junk.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(JunkBytes)]
    [Arguments(LongJunkBytes)]
    public async Task ReadPacket_JunkBetweenFrames_IsSkipped(int length, CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        var offsets = FrameOffsets(file);
        var junked = Insert(file, offsets[0], Junk(length));
        await Assert.That(CountPackets(junked)).IsEqualTo(offsets.Count);
        var between = Insert(file, offsets[1], Junk(length));
        await Assert.That(CountPackets(between)).IsGreaterThanOrEqualTo(offsets.Count - 1);
    }

    /// <summary>Checks that junk with no frame after it ends the file.</summary>
    /// <param name="length">The bytes of junk.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(JunkBytes)]
    [Arguments(LongJunkBytes)]
    public async Task ReadPacket_JunkAtTheEnd_EndsTheFile(int length, CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        var offsets = FrameOffsets(file);
        var junked = Insert(file, file.Length, Junk(length));
        await Assert.That(CountPackets(junked)).IsGreaterThanOrEqualTo(offsets.Count - 1);
        var zeros = Insert(file, file.Length, new byte[length]);
        await Assert.That(CountPackets(zeros)).IsGreaterThanOrEqualTo(offsets.Count - 1);
    }

    /// <summary>Checks that a file cut at any byte of its end reads the whole frames and stops.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_CutAtEveryByteOfTheEnd_ReadsWholeFramesOnly(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        var whole = CountPackets(file);
        for (var cut = 1; cut <= TailBytes; cut++)
        {
            var packets = CountPackets(file.AsSpan(0, file.Length - cut).ToArray());
            await Assert.That(packets).IsLessThanOrEqualTo(whole);
            await Assert.That(packets).IsGreaterThanOrEqualTo(whole - LostFrames);
        }
    }

    /// <summary>Checks that a file cut inside its first frame's header reads nothing.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_CutInsideTheFirstFrame_ReadsNothing(CancellationToken cancellationToken)
    {
        var file = Encode(ShortFrames, cancellationToken);
        for (var length = InformationEnd; length < InformationEnd + MetadataBytes; length++)
        {
            await Assert.That(CountPackets(file.AsSpan(0, length).ToArray())).IsLessThanOrEqualTo(0);
        }
    }

    /// <summary>Checks that reading ends cleanly and that the null packet is refused.</summary>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_NullPacket_Throws(CancellationToken cancellationToken)
    {
        using var container = Required.Value(Open(Encode(ShortFrames, cancellationToken)));
        await Assert.That(() => container.ReadPacket(TestArguments.Null<MediaPacket>())).Throws<ArgumentNullException>();
    }
}
