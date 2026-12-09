// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.Asf;
using static HyperCodecs.Tests.AsfTestFiles;
using static HyperCodecs.Tests.AsfTestReads;

namespace HyperCodecs.Tests;

/// <summary>Checks that the header object of an ASF file is read for its streams and properties, and that files with damaged headers are refused.</summary>
public sealed class AsfHeaderReaderTests
{
    /// <summary>The size a header object claims that is below the size of its fixed part.</summary>
    private const int TooSmallHeader = 26;

    /// <summary>A header size far longer than any test file.</summary>
    private const int FarPastTheFile = 100_000;

    /// <summary>The bytes after the identifier and size that a short object test writes.</summary>
    private const int Tail = 100;

    /// <summary>The bytes of a file properties object that is too short.</summary>
    private const int ShortProperties = 10;

    /// <summary>A packet size that is bigger than the maximum the reader accepts.</summary>
    private const int HugePacket = (1 << 24) + 1;

    /// <summary>The smallest packet size of a header that gives more than its maximum.</summary>
    private const int BiggerMinimum = 300;

    /// <summary>The size an unknown object inside a header claims, which is more than the header holds.</summary>
    private const int ClaimedSize = 5000;

    /// <summary>The tracks of a header with both standard streams.</summary>
    private const int BothTracks = 2;

    /// <summary>The bytes of the data object's header, which a data object that is too short has fewer than.</summary>
    private const int ShortData = 30;

    /// <summary>The identifier of an object this library does not read.</summary>
    private static readonly Guid ContentDescription = new("75B22633-668E-11CF-A6D9-00AA0062CE6C");

    /// <summary>The identifier of a stream type this library does not expose.</summary>
    private static readonly Guid CommandMedia = new("59DACFC0-59E6-11D0-A3AC-00A0C90348F6");

    /// <summary>Checks that a file which starts with the header identifier but not a header object of a usable size is not opened.</summary>
    /// <param name="size">The size the object claims.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(10)]
    [Arguments(TooSmallHeader)]
    [Arguments(FarPastTheFile)]
    public async Task Open_HeaderObjectWithAnUnusableSize_IsNull(int size)
    {
        var file = new AsfTestWriter().ObjectHeader(AsfGuids.Header, size).Zeros(Tail).ToArray();

        await Assert.That(TryOpen(file)).IsNull();
    }

    /// <summary>Checks that a header with no file properties object is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_NoFileProperties_IsNull()
    {
        var file = Join(Header(AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, [])), DataObject());

        await Assert.That(TryOpen(file)).IsNull();
    }

    /// <summary>Checks that a file properties object too short for its fields, or with unusable packet sizes, is not opened.</summary>
    /// <param name="minimum">The smallest packet size.</param>
    /// <param name="maximum">The largest packet size.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(BiggerMinimum, PacketSize)]
    [Arguments(PacketSize, HugePacket)]
    public async Task Open_UnusablePacketSizes_IsNull(int minimum, int maximum)
    {
        var file = Join(Header(FileProperties(StandardPlayMilliseconds, 0, minimum, maximum), AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, [])), DataObject());

        await Assert.That(TryOpen(file)).IsNull();
    }

    /// <summary>Checks that a file properties object that holds fewer bytes than its fields is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_ShortFileProperties_IsNull()
    {
        var shortProperties = AsfTestWriter.Object(AsfGuids.FileProperties, new byte[ShortProperties]);
        var file = Join(Header(shortProperties, AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, [])), DataObject());

        await Assert.That(TryOpen(file)).IsNull();
    }

    /// <summary>Checks that a header whose only stream is of a type this library does not expose is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_NoExposedStream_IsNull()
    {
        var file = Join(Header(FileProperties(StandardPlayMilliseconds), StreamObject(CommandMedia, AudioNumber, [], 0)), DataObject());

        await Assert.That(TryOpen(file)).IsNull();
    }

    /// <summary>Checks that when two streams use one stream number the first is kept.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DuplicateStreamNumber_KeepsTheFirstStream()
    {
        var header = Header(
            FileProperties(StandardPlayMilliseconds),
            AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []),
            VideoStream(AudioNumber, "MJPG", PictureSize, PictureSize, []));

        using var container = Open(Join(header, DataObject()));

        await Assert.That(container.Tracks.Count).IsEqualTo(1);
        await Assert.That(container.Tracks[0].Kind).IsEqualTo(MediaTrackKind.Audio);
    }

    /// <summary>Checks that objects in the header that the reader does not use are skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_UnknownHeaderObjects_AreSkipped()
    {
        var unknown = AsfTestWriter.Object(ContentDescription, new byte[Tail]);
        var header = Header(unknown, FileProperties(StandardPlayMilliseconds), AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []), unknown);

        using var container = Open(Join(header, DataObject()));

        await Assert.That(container.Tracks.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a header sub-object whose size runs past the header ends the sub-objects.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SubObjectLongerThanTheHeader_StopsReadingSubObjects()
    {
        var runaway = new AsfTestWriter().ObjectHeader(ContentDescription, ClaimedSize).ToArray();
        var sound = AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []);
        var header = Header(FileProperties(StandardPlayMilliseconds), sound, runaway, VideoStream(VideoNumber, "MJPG", PictureSize, PictureSize, []));

        using var container = Open(Join(header, DataObject()));

        await Assert.That(container.Tracks.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a file with only sound seeks on its first stream, and with both streams the tracks follow the order of the stream objects.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SoundAndPictures_ExposesBothInOrder()
    {
        var sound = Join(Header(FileProperties(StandardPlayMilliseconds), AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, [])), DataObject());

        using var soundOnly = Open(sound);
        using var both = Open(Standard());

        await Assert.That(soundOnly.Seek(TimeSpan.Zero)).IsTrue();
        await Assert.That(both.Tracks.Count).IsEqualTo(BothTracks);
        await Assert.That(both.Tracks[0].Kind).IsEqualTo(MediaTrackKind.Audio);
        await Assert.That(both.Tracks[1].Kind).IsEqualTo(MediaTrackKind.Video);
    }

    /// <summary>Checks that a header with no data object after it is not opened, and neither is one whose data object is too short.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_NoUsableDataObject_IsNull()
    {
        var header = StandardHeader();
        var shortData = new AsfTestWriter().ObjectHeader(AsfGuids.Data, ShortData).Zeros(ShortData - AsfObjectHeader.Length).ToArray();
        var notData = AsfTestWriter.Object(ContentDescription, new byte[Tail]);

        await Assert.That(TryOpen(header)).IsNull();
        await Assert.That(TryOpen(Join(header, shortData))).IsNull();
        await Assert.That(TryOpen(Join(header, notData))).IsNull();
    }
}
