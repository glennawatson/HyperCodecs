// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;
using HyperCodecs.Containers.Asf;
using static HyperCodecs.Tests.AsfTestFiles;
using static HyperCodecs.Tests.AsfTestReads;

namespace HyperCodecs.Tests;

/// <summary>Checks that the data object of an ASF file is walked packet by packet: how many packets, how far, and what happens at damaged and cut packets.</summary>
public sealed class AsfFileReaderTests
{
    /// <summary>The objects of a file of two packets.</summary>
    private const int Pair = 2;

    /// <summary>The bytes of a sound object.</summary>
    private const int AudioLength = 40;

    /// <summary>The presentation time of the later object in milliseconds.</summary>
    private const int LaterMilliseconds = 100;

    /// <summary>The seconds of <see cref="LaterMilliseconds"/> plus the sound object's duration.</summary>
    private const double LastEnd = 0.1 + ((double)AudioLength / BytesPerSecond);

    /// <summary>The largest difference allowed between expected and read seconds.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>A size the data object claims that is far past the file.</summary>
    private const long FarPastTheFile = 1L << 40;

    /// <summary>The smallest packet size of the variable-size files.</summary>
    private const int MinimumPacket = 150;

    /// <summary>The size of the shorter packet of the variable-size files.</summary>
    private const int ShortPacket = 120;

    /// <summary>The size of the longer packet of the variable-size files.</summary>
    private const int LongPacket = 200;

    /// <summary>The bytes taken off the end of a file to cut its last packet.</summary>
    private const int CutBytes = 10;

    /// <summary>The offset of the padding field in a packet that states its padding and not its length.</summary>
    private const int PaddingFieldAt = 2;

    /// <summary>The size a cut data object claims.</summary>
    private const int DataClaim = 200;

    /// <summary>The bytes of a cut data object after its identifier and size, which are fewer than its packet count needs.</summary>
    private const int DataStub = 10;

    /// <summary>The bytes of junk in front of the file in the offset test.</summary>
    private const int JunkLength = 5;

    /// <summary>The seed of the second block of bytes.</summary>
    private const int SecondSeed = 80;

    /// <summary>The seconds the standard files play.</summary>
    private const double StandardSeconds = 1.0;

    /// <summary>The layout of the packets of the equal-size files.</summary>
    private static readonly AsfTestPacketLayout Layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

    /// <summary>Checks that a data object that claims to reach past the end of the file is read to the end of the file.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DataObjectLongerThanTheFile_ReadsToTheEndOfTheFile()
    {
        var data = WithObjectSize(TwoPacketData(), FarPastTheFile);

        var reads = ReadAll(Join(StandardHeader(), data));

        await Assert.That(reads.Count).IsEqualTo(Pair);
    }

    /// <summary>Checks that the data object's packet count limits how many packets are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_PacketCountBelowThePacketsPresent_StopsAtTheCount()
    {
        var data = DataObject(1, Packet(Layout, Whole(AudioNumber, true, 0, 0, Bytes(AudioLength, 1))), Packet(Layout, Whole(AudioNumber, true, 1, 0, Bytes(AudioLength, SecondSeed))));

        var reads = ReadAll(Join(StandardHeader(), data));

        await Assert.That(reads.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a data object that gives no packet count is read to its end.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_PacketCountZero_ReadsEveryPacket()
    {
        var data = DataObject(0, Packet(Layout, Whole(AudioNumber, true, 0, 0, Bytes(AudioLength, 1))), Packet(Layout, Whole(AudioNumber, true, 1, 0, Bytes(AudioLength, SecondSeed))));

        var reads = ReadAll(Join(StandardHeader(), data));

        await Assert.That(reads.Count).IsEqualTo(Pair);
    }

    /// <summary>Checks that a file with no play duration plays until its last object ends.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_NoPlayDuration_PlaysToTheEndOfTheLastObject()
    {
        var header = Header(FileProperties(0), AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []));
        var data = DataObject(Packet(Layout, Whole(AudioNumber, true, 0, LaterMilliseconds, Bytes(AudioLength, 1))));

        using var container = Open(Join(header, data));

        await Assert.That(container.Duration.TotalSeconds).IsEqualTo(LastEnd).Within(Tolerance);
    }

    /// <summary>Checks that a file with a play duration plays that long.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_PlayDuration_IsTheDuration()
    {
        using var container = Open(Standard());

        await Assert.That(container.Duration.TotalSeconds).IsEqualTo(StandardSeconds).Within(Tolerance);
    }

    /// <summary>Checks that a last packet cut short by the end of the file is ignored and the packets before it are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_LastPacketCutShort_ReadsThePacketsBeforeIt()
    {
        var file = Join(StandardHeader(), TwoPacketData());

        var reads = ReadAll(file[..(file.Length - CutBytes)]);

        await Assert.That(reads.Count).IsEqualTo(1);
    }

    /// <summary>Checks that packets of different lengths are each read to the length they state.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_VariablePacketSizes_AdvancesByEachPacketsLength()
    {
        var header = Header(FileProperties(StandardPlayMilliseconds, 0, ShortPacket, PacketSize), AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []));
        var first = Packet(new(ShortPacket, true, false, true, true, 0), Whole(AudioNumber, true, 0, 0, Bytes(AudioLength, 1)));
        var second = Packet(new(LongPacket, true, false, true, true, 0), Whole(AudioNumber, true, 1, LaterMilliseconds, Bytes(AudioLength, SecondSeed)));

        var reads = ReadAll(Join(header, DataObject(first, second)));

        await Assert.That(reads.Count).IsEqualTo(Pair);
        await Assert.That(reads[1].Data).IsEquivalentTo(Bytes(AudioLength, SecondSeed));
    }

    /// <summary>Checks that a packet shorter than the file's smallest packet size is followed by padding up to that size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_PacketShorterThanTheMinimum_IsFollowedByPaddingToTheMinimum()
    {
        var header = Header(FileProperties(StandardPlayMilliseconds, 0, MinimumPacket, PacketSize), AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []));
        var first = Packet(new(ShortPacket, true, false, true, true, 0), Whole(AudioNumber, true, 0, 0, Bytes(AudioLength, 1)));
        var second = Packet(new(ShortPacket, true, false, true, true, 0), Whole(AudioNumber, true, 1, LaterMilliseconds, Bytes(AudioLength, SecondSeed)));

        var reads = ReadAll(Join(header, DataObject(Join(first, new byte[MinimumPacket - ShortPacket]), second)));

        await Assert.That(reads.Count).IsEqualTo(Pair);
        await Assert.That(reads[1].Data).IsEquivalentTo(Bytes(AudioLength, SecondSeed));
    }

    /// <summary>Checks that a packet whose padding does not fit is skipped, and the packets after it are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DamagedPacket_IsSkipped()
    {
        var damaged = Packet(Layout, Whole(AudioNumber, true, 0, 0, Bytes(AudioLength, 1)));
        damaged[PaddingFieldAt] = byte.MaxValue;
        damaged[PaddingFieldAt + 1] = byte.MaxValue;
        var good = Packet(Layout, Whole(AudioNumber, true, 1, 0, Bytes(AudioLength, SecondSeed)));

        var reads = ReadAll(Join(StandardHeader(), DataObject(damaged, good)));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Data).IsEquivalentTo(Bytes(AudioLength, SecondSeed));
    }

    /// <summary>Checks that reading is stopped by a cancelled token, and the rented buffers are given back.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CancelledToken_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await using var stream = new MemoryStream(Join(StandardHeader(), TwoPacketData()));
        var window = new FileWindow(stream);
        try
        {
            await Assert.That(() => AsfFileReader.Read(window, 0, cancellation.Token)).Throws<OperationCanceledException>();
        }
        finally
        {
            window.Release();
        }
    }

    /// <summary>Checks that a file that starts partway into its stream is read from there, and the stream is left where it was.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_FileAfterJunk_ReadsFromTheStreamPosition()
    {
        var file = Join(new byte[JunkLength], StandardHeader(), TwoPacketData());
        await using var stream = new MemoryStream(file) { Position = JunkLength };

        using var container = AsfContainer.TryOpen(stream);

        await Assert.That(stream.Position).IsEqualTo(JunkLength);
        await Assert.That(container).IsNotNull();
        await Assert.That(ReadAll(Required.Value(container)).Count).IsEqualTo(Pair);
    }

    /// <summary>Checks that a file that ends inside the data object's own header, before the packet count, is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_FileEndsInsideTheDataObjectHeader_IsNull()
    {
        var data = new AsfTestWriter().ObjectHeader(AsfGuids.Data, DataClaim).Zeros(DataStub).ToArray();

        await Assert.That(TryOpen(Join(StandardHeader(), data))).IsNull();
    }

    /// <summary>Builds a data object of two packets, each with one sound object.</summary>
    /// <returns>The object.</returns>
    private static byte[] TwoPacketData() => DataObject(
        Packet(Layout, Whole(AudioNumber, true, 0, 0, Bytes(AudioLength, 1))),
        Packet(Layout, Whole(AudioNumber, true, 1, LaterMilliseconds, Bytes(AudioLength, SecondSeed))));
}
