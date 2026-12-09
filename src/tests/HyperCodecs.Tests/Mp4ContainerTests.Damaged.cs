// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks the files that open with a damaged or oversized movie box, and samples the file does not hold.</summary>
public sealed partial class Mp4ContainerTests
{
    /// <summary>The size field of a movie box larger than any the reader will take.</summary>
    private const uint OversizedMovie = 0x2000_0000;

    /// <summary>The size field value that says a 64 bit size follows.</summary>
    private const uint LargeMarker = 1;

    /// <summary>A 64 bit size that is smaller than the header that carries it.</summary>
    private const int TinyLargeSize = 10;

    /// <summary>The bytes a lying stream claims beyond the ones it holds.</summary>
    private const int ClaimedExtra = 4096;

    /// <summary>The size of the timed text sample the damaged file claims.</summary>
    private const int ClaimedTextSize = 1000;

    /// <summary>The track id of the second track of the damaged file.</summary>
    private const int SecondTrack = 2;

    /// <summary>The width and height of the visual entries.</summary>
    private const int Side = 64;

    /// <summary>The bytes of the file type box of the files under test.</summary>
    private static readonly byte[] FileType = Mp4TestBoxes.Box("ftyp", Mp4TestBoxes.Text("isom"), Mp4TestBoxes.Number(0), Mp4TestBoxes.Text("isom"));

    /// <summary>Checks that a movie box larger than the reader accepts stops the file from opening.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_OversizedMovieBox_ReturnsNull()
    {
        var file = Mp4TestBoxes.Join(FileType, Mp4TestBoxes.Number(OversizedMovie), Mp4TestBoxes.Text("moov"));
        using var container = MediaContainers.Open(new AsfTestLyingStream(file, (long)file.Length + OversizedMovie));
        await Assert.That(container).IsNull();
    }

    /// <summary>Checks that a movie box with a 64 bit size smaller than its header stops the file from opening.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_MovieBoxWithADamagedHeader_ReturnsNull()
    {
        var file = Mp4TestBoxes.Join(FileType, Mp4TestBoxes.Number(LargeMarker), Mp4TestBoxes.Text("moov"), Mp4TestBoxes.Long(TinyLargeSize));
        using var container = MediaContainers.Open(new MemoryStream(file));
        await Assert.That(container).IsNull();
    }

    /// <summary>Checks that a timed text sample the stream cannot supply ends the packets.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_TextSampleBeyondTheEndOfTheStream_ReturnsFalse()
    {
        var sizes = Mp4TestBoxes.FullBox("stsz", 0, 0, Mp4TestBoxes.Number(ClaimedTextSize, 1));
        var text = new Mp4TestTrack("text", Mp4TestBoxes.Box("tx3g", Mp4TestBoxes.Zeros(Side))) { OmittedBoxes = ["stsz"], ExtraBoxes = [sizes] };
        var file = Mp4TestFile.Build(text, new Mp4TestTrack("vide", Mp4TestSampleEntries.Video("avc1", Side, Side, Mp4TestBoxes.Box("avcC", [0x01]))) { Identifier = SecondTrack });
        using var container = Required.Value(MediaContainers.Open(new AsfTestLyingStream(file, (long)file.Length + ClaimedExtra)));
        var packet = new MediaPacket();
        var reads = new List<bool>();
        for (var index = 0; index < container.Tracks.Count + 1; index++)
        {
            reads.Add(container.ReadPacket(packet));
        }

        await Assert.That(reads.Contains(false)).IsTrue();
    }

    /// <summary>Checks that a sample whose offset or size is negative is refused with a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPacket_SampleWithANegativeSize_ThrowsInvalidData()
    {
        var sizes = Mp4TestBoxes.FullBox("stsz", 0, 0, Mp4TestBoxes.Number(0, 1), Mp4TestBoxes.Signed(-1));
        var track = new Mp4TestTrack("vide", Mp4TestSampleEntries.Video("avc1", Side, Side, Mp4TestBoxes.Box("avcC", [0x01]))) { OmittedBoxes = ["stsz"], ExtraBoxes = [sizes] };
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(Mp4TestFile.Build(track))));
        var packet = new MediaPacket();
        await Assert.That(() => container.ReadPacket(packet)).Throws<InvalidDataException>();
    }
}
