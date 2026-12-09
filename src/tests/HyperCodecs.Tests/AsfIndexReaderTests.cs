// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.Asf;
using static HyperCodecs.Tests.AsfTestFiles;
using static HyperCodecs.Tests.AsfTestReads;

namespace HyperCodecs.Tests;

/// <summary>Checks that the simple index and index objects after an ASF file's data object give the packet a seek starts from, and that unusable indexes fall back to a seek by time.</summary>
public sealed class AsfIndexReaderTests
{
    /// <summary>The index type of the nearest past clean point.</summary>
    private const int CleanPoint = 3;

    /// <summary>The index type of the nearest past data packet.</summary>
    private const int NearestPacket = 1;

    /// <summary>The offset of the specifier count in an index object.</summary>
    private const int SpecifierCountAt = 24 + 4;

    /// <summary>The blocks of the two-block index.</summary>
    private const int TwoBlocks = 2;

    /// <summary>The largest difference allowed between expected and read seconds.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The pictures in the seek files, one in each packet.</summary>
    private const int PictureCount = 6;

    /// <summary>The milliseconds between pictures.</summary>
    private const int PictureMilliseconds = 100;

    /// <summary>The seconds of the second key frame, which is the fourth picture.</summary>
    private const double SecondKey = 0.3;

    /// <summary>The picture number of the second key frame.</summary>
    private const int SecondKeyPicture = 3;

    /// <summary>The milliseconds between index steps.</summary>
    private const int StepMilliseconds = 200;

    /// <summary>The bytes of a picture.</summary>
    private const int PictureLength = 20;

    /// <summary>A time between the second key frame and the next picture.</summary>
    private const double AfterSecondKey = 0.45;

    /// <summary>A time just after the first picture.</summary>
    private const double AfterFirst = 0.1;

    /// <summary>A time far past the end of the file.</summary>
    private const double PastTheEnd = 10;

    /// <summary>The offset of the packet of the second key frame, counted from the first packet.</summary>
    private const uint SecondKeyOffset = SecondKeyPicture * PacketSize;

    /// <summary>A packet number far past the end of the file.</summary>
    private const uint FarPacket = 100;

    /// <summary>The size an index object claims that is smaller than its fixed part.</summary>
    private const int TooSmall = 30;

    /// <summary>The offset of the entry count in a simple index object.</summary>
    private const int SimpleCountAt = 24 + 28;

    /// <summary>The entries a simple index claims that it does not hold.</summary>
    private const uint ClaimedEntries = 1000;

    /// <summary>The entries a full index block claims that it does not hold.</summary>
    private const int ClaimedBlockEntries = 1000;

    /// <summary>The blocks a full index claims that it does not hold.</summary>
    private const int ClaimedBlocks = 5;

    /// <summary>The block position added to the entries of the second block in the two-block test.</summary>
    private const long SecondBlockPosition = SecondKeyOffset;

    /// <summary>The seconds past which a seek reaches the last step of the two-block index.</summary>
    private const double LastStepTime = 0.9;

    /// <summary>The bytes of an unknown object put between the data object and the index.</summary>
    private const int UnknownLength = 40;

    /// <summary>The size an object after the data object claims that is past the end of the file.</summary>
    private const int RunawaySize = 5000;

    /// <summary>The minimum packet size of the files whose packets vary in size.</summary>
    private const int MinimumPacket = 200;

    /// <summary>The identifier of an object this library does not read.</summary>
    private static readonly Guid Unknown = new("D6E229D4-35DA-11D1-9034-00A0C90349BE");

    /// <summary>The layout of the packets of the seek files.</summary>
    private static readonly AsfTestPacketLayout Layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

    /// <summary>Checks that a simple index gives the key frame packet of each step, and a seek lands on the last key frame at or before the time.</summary>
    /// <param name="seconds">The time to seek to.</param>
    /// <param name="expected">The time of the first picture read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AfterSecondKey, SecondKey)]
    [Arguments(AfterFirst, 0.0)]
    [Arguments(SecondKey, SecondKey)]
    [Arguments(PastTheEnd, SecondKey)]
    public async Task Seek_SimpleIndex_LandsOnTheKeyFrameAtOrBefore(double seconds, double expected)
    {
        var file = SeekFile(SimpleIndex(StepMilliseconds, 0, 0, SecondKeyPicture, SecondKeyPicture, SecondKeyPicture));

        await Assert.That(TimeAfterSeek(file, seconds)).IsEqualTo(expected).Within(Tolerance);
    }

    /// <summary>Checks that an index object gives the same seeks.</summary>
    /// <param name="seconds">The time to seek to.</param>
    /// <param name="expected">The time of the first picture read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AfterSecondKey, SecondKey)]
    [Arguments(AfterFirst, 0.0)]
    public async Task Seek_IndexObject_LandsOnTheKeyFrameAtOrBefore(double seconds, double expected)
    {
        var file = SeekFile(IndexObject(StepMilliseconds, VideoNumber, CleanPoint, 0, 0, 0, SecondKeyOffset, SecondKeyOffset, SecondKeyOffset));

        await Assert.That(TimeAfterSeek(file, seconds)).IsEqualTo(expected).Within(Tolerance);
    }

    /// <summary>Checks that an index object of several specifiers and blocks gives the column of the picture stream's clean points, adds block positions, and skips steps with no entry.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_IndexWithTwoSpecifiersAndBlocks_UsesThePictureColumn()
    {
        AsfTestIndexSpecifier[] specifiers = [new(AudioNumber, NearestPacket), new(VideoNumber, CleanPoint)];
        var first = new AsfTestIndexBlock([0, 0], [0, 0, 0, 0], -1);
        var second = new AsfTestIndexBlock([0, SecondBlockPosition], [0, 0, 0, 0, 0, uint.MaxValue], -1);
        var file = SeekFile(IndexBlocks(StepMilliseconds, TwoBlocks, specifiers, first, second));

        await Assert.That(TimeAfterSeek(file, LastStepTime)).IsEqualTo(SecondKey).Within(Tolerance);
    }

    /// <summary>Checks that a step with no entry takes the nearest earlier entry, and that with no earlier entry the seek starts at the beginning.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_StepsWithNoEntry_WalkBack()
    {
        var walksBack = SeekFile(SimpleIndex(StepMilliseconds, 0, uint.MaxValue, uint.MaxValue));
        var noneBefore = SeekFile(SimpleIndex(StepMilliseconds, uint.MaxValue, uint.MaxValue, SecondKeyPicture));

        await Assert.That(TimeAfterSeek(walksBack, AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
        await Assert.That(TimeAfterSeek(noneBefore, AfterFirst)).IsEqualTo(0).Within(Tolerance);
    }

    /// <summary>Checks that an index that names a packet after the time, or past every packet, is not trusted and the seek goes by time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_IndexNamingTheWrongPacket_GoesByTime()
    {
        var late = SeekFile(SimpleIndex(StepMilliseconds, SecondKeyPicture + 1, SecondKeyPicture + 1));
        var pastTheEnd = SeekFile(SimpleIndex(StepMilliseconds, FarPacket));

        await Assert.That(TimeAfterSeek(late, AfterFirst)).IsEqualTo(0).Within(Tolerance);
        await Assert.That(TimeAfterSeek(pastTheEnd, AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
    }

    /// <summary>Checks that files with no index, or with an index that cannot be used, seek by time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_NoUsableIndex_GoesByTime()
    {
        var none = SeekFile();
        var otherStream = SeekFile(IndexObject(StepMilliseconds, AudioNumber, CleanPoint, 0, 0, SecondKeyOffset));
        var otherType = SeekFile(IndexObject(StepMilliseconds, VideoNumber, NearestPacket, 0, 0, SecondKeyOffset));
        var zeroInterval = SeekFile(SimpleIndex(0, 0, SecondKeyPicture));
        var tooSmall = SeekFile(new AsfTestWriter().ObjectHeader(AsfGuids.SimpleIndex, TooSmall).Zeros(TooSmall - AsfObjectHeader.Length).ToArray());
        var tooSmallFull = SeekFile(new AsfTestWriter().ObjectHeader(AsfGuids.Index, TooSmall).Zeros(TooSmall - AsfObjectHeader.Length).ToArray());
        var noSpecifiers = SeekFile(IndexBlocks(StepMilliseconds, 0, []));
        var zeroFullInterval = SeekFile(IndexObject(0, VideoNumber, CleanPoint, 0, 0, SecondKeyOffset));

        foreach (var file in new[] { none, otherStream, otherType, zeroInterval, tooSmall, tooSmallFull, noSpecifiers, zeroFullInterval })
        {
            await Assert.That(TimeAfterSeek(file, AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
        }
    }

    /// <summary>Checks that a simple index is not used when packets vary in size, because packet numbers then do not give offsets.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_SimpleIndexWithVariablePackets_GoesByTime()
    {
        var sound = AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []);
        var header = Header(FileProperties(StandardPlayMilliseconds, 0, MinimumPacket, PacketSize), sound, VideoStream(VideoNumber, "MJPG", PictureSize, PictureSize, []));
        var file = Join(header, DataObject(Pictures(new(PacketSize, true, false, true, true, 0))), SimpleIndex(StepMilliseconds, 0, SecondKeyPicture));

        await Assert.That(TimeAfterSeek(file, AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
    }

    /// <summary>Checks that an index that claims more entries or blocks than it holds is read as far as it goes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_IndexClaimingMoreThanItHolds_IsReadAsFarAsItGoes()
    {
        var simple = WithDoubleWord(SimpleIndex(StepMilliseconds, 0, 0, SecondKeyPicture), SimpleCountAt, ClaimedEntries);
        AsfTestIndexSpecifier[] specifier = [new(VideoNumber, CleanPoint)];
        var moreBlocks = IndexBlocks(StepMilliseconds, ClaimedBlocks, specifier, new AsfTestIndexBlock([0], [0, 0, SecondKeyOffset], -1));
        var moreEntries = IndexBlocks(StepMilliseconds, 1, specifier, new AsfTestIndexBlock([0], [0, 0, SecondKeyOffset], ClaimedBlockEntries));
        var manySpecifiers = WithDoubleWord(IndexObject(StepMilliseconds, VideoNumber, CleanPoint, 0, 0), SpecifierCountAt, ClaimedBlockEntries);

        await Assert.That(TimeAfterSeek(SeekFile(simple), AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
        await Assert.That(TimeAfterSeek(SeekFile(moreBlocks), AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
        await Assert.That(TimeAfterSeek(SeekFile(moreEntries), AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
        await Assert.That(TimeAfterSeek(SeekFile(manySpecifiers), AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
    }

    /// <summary>Checks that other objects between the data object and the index are skipped, and that an object running past the file ends the search.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_ObjectsBeforeTheIndex_AreSkipped()
    {
        var unknown = AsfTestWriter.Object(Unknown, new byte[UnknownLength]);
        var runaway = new AsfTestWriter().ObjectHeader(Unknown, RunawaySize).ToArray();
        var found = SeekFile(unknown, SimpleIndex(StepMilliseconds, 0, 0, SecondKeyPicture));
        var stopped = SeekFile(runaway);

        await Assert.That(TimeAfterSeek(found, AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
        await Assert.That(TimeAfterSeek(stopped, AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
    }

    /// <summary>Checks that an index is not looked for after a data object that runs past the end of the file.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Seek_DataObjectRunningPastTheFile_HasNoIndex()
    {
        var file = Join(StandardHeader(), WithObjectSize(DataObject(Pictures(Layout)), RunawaySize * RunawaySize));

        await Assert.That(TimeAfterSeek(file, AfterSecondKey)).IsEqualTo(SecondKey).Within(Tolerance);
    }

    /// <summary>Builds a file of six pictures, one in each packet, key frames at the first and fourth, followed by the given objects.</summary>
    /// <param name="after">The objects after the data object.</param>
    /// <returns>The file.</returns>
    private static byte[] SeekFile(params byte[][] after) => Join([StandardHeader(), DataObject(Pictures(Layout)), .. after]);

    /// <summary>Builds the packets of the seek files.</summary>
    /// <param name="layout">The packet layout.</param>
    /// <returns>The packets.</returns>
    private static byte[][] Pictures(AsfTestPacketLayout layout)
    {
        var packets = new byte[PictureCount][];
        for (var picture = 0; picture < packets.Length; picture++)
        {
            var key = picture is 0 or SecondKeyPicture;
            packets[picture] = Packet(layout, Whole(VideoNumber, key, picture, picture * PictureMilliseconds, Bytes(PictureLength, picture)));
        }

        return packets;
    }

    /// <summary>Opens a file, seeks, and gives the time of the first packet read.</summary>
    /// <param name="file">The file.</param>
    /// <param name="seconds">The time to seek to.</param>
    /// <returns>The packet's time in seconds.</returns>
    private static double TimeAfterSeek(byte[] file, double seconds)
    {
        using var container = Open(file);
        var packet = new MediaPacket();
        _ = container.Seek(TimeSpan.FromSeconds(seconds));
        _ = container.ReadPacket(packet);
        return packet.Time;
    }
}
