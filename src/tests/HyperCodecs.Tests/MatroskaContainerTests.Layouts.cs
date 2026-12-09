// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests Matroska files built from their elements: codec names, damaged private data, elements of unknown size and block groups.</summary>
public sealed partial class MatroskaContainerTests
{
    /// <summary>The identifier of a track entry.</summary>
    private const uint TrackEntry = 0xAE;

    /// <summary>The identifier of a track number.</summary>
    private const uint TrackNumber = 0xD7;

    /// <summary>The identifier of a track type.</summary>
    private const uint TrackType = 0x83;

    /// <summary>The identifier of a codec name.</summary>
    private const uint CodecName = 0x86;

    /// <summary>The identifier of a default duration.</summary>
    private const uint DefaultDuration = 0x23E383;

    /// <summary>The identifier of a codec delay.</summary>
    private const uint CodecDelay = 0x56AA;

    /// <summary>The track type of sound.</summary>
    private const int SoundTrackType = 2;

    /// <summary>An identifier below the track type.</summary>
    private const uint BeforeTrackType = 0x81;

    /// <summary>An identifier between the track type and the codec name.</summary>
    private const uint BeforeCodecName = 0x84;

    /// <summary>An identifier between the codec name and the track number.</summary>
    private const uint BeforeTrackNumber = 0x9F;

    /// <summary>An identifier above the sound settings.</summary>
    private const uint AfterAudio = 0xE2;

    /// <summary>An identifier just above the codec delay.</summary>
    private const uint AfterCodecDelay = 0x56AB;

    /// <summary>An identifier just above the codec private data.</summary>
    private const uint AfterCodecPrivate = 0x63A3;

    /// <summary>An identifier just above the default duration.</summary>
    private const uint AfterDefaultDuration = 0x23E384;

    /// <summary>The track number of the test sound track.</summary>
    private const int SoundNumber = 1;

    /// <summary>The channels of the test sound track.</summary>
    private const int SoundChannels = 2;

    /// <summary>The samples a second of the test sound track.</summary>
    private const int SoundRate = 8_000;

    /// <summary>The bits of a PCM sample.</summary>
    private const int PcmBits = 16;

    /// <summary>The bits of a floating point sample.</summary>
    private const int FloatBits = 32;

    /// <summary>The bytes of a test frame.</summary>
    private const int LayoutFrameBytes = 6;

    /// <summary>The timestamp of the second block, in timestamp units.</summary>
    private const int SecondBlockTime = 20;

    /// <summary>The duration of a block group, in timestamp units.</summary>
    private const int GroupDuration = 40;

    /// <summary>The time scale of the file, in seconds a unit.</summary>
    private const double UnitSeconds = 0.001;

    /// <summary>The size that a small element says it has, which is over the most that is read.</summary>
    private const ulong HugeSize = 1UL << 40;

    /// <summary>The size that a number element says it has, which is more than the file holds.</summary>
    private const ulong EightBytes = 8;

    /// <summary>The codec name of little-endian integer PCM.</summary>
    private const string PcmName = "A_PCM/INT/LIT";

    /// <summary>The failure when a built file does not open.</summary>
    private const string NotMatroska = "The file was not recognized.";

    /// <summary>Gets cluster timestamps that cannot be read.</summary>
    /// <returns>The timestamps.</returns>
    public static IEnumerable<Func<byte[]>> BadTimestamps()
    {
        yield return static () => MatroskaTestFiles.UnknownSize(MatroskaTestFiles.ClusterTimestamp);
        yield return static () => MatroskaTestFiles.OverstatedSize(MatroskaTestFiles.ClusterTimestamp, EightBytes, [1, 1]);
    }

    /// <summary>Checks that PCM tracks give their codec and the bits of a sample.</summary>
    /// <param name="codec">The codec name.</param>
    /// <param name="bits">The bits of a sample.</param>
    /// <param name="expected">The coding the track has.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The built file did not open.</exception>
    [Test]
    [Arguments(PcmName, PcmBits, MediaCodec.Pcm)]
    [Arguments("A_PCM/FLOAT/IEEE", FloatBits, MediaCodec.PcmFloat)]
    [Arguments("A_UNHEARD_OF", 0, MediaCodec.Unknown)]
    public async Task Open_SoundTrackCodec_GivesTheCodingAndBits(string codec, int bits, MediaCodec expected)
    {
        await using var stream = new MemoryStream(MatroskaTestFiles.File(SoundTracks(codec, bits, [])));
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException(NotMatroska);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(expected);
        await Assert.That(container.Tracks[0].BitsPerSample).IsEqualTo(bits);
    }

    /// <summary>Checks that Vorbis private data that is damaged leaves the codec unknown, and good data gives Vorbis.</summary>
    /// <param name="configuration">The codec private data.</param>
    /// <param name="expected">The coding the track has.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The built file did not open.</exception>
    [Test]
    [Arguments(new byte[] { }, MediaCodec.Unknown)]
    [Arguments(new byte[] { 3, 1, 1, 0, 0, 0 }, MediaCodec.Unknown)]
    [Arguments(new byte[] { 2 }, MediaCodec.Unknown)]
    [Arguments(new byte[] { 2, 1, 255 }, MediaCodec.Unknown)]
    [Arguments(new byte[] { 2, 5, 5, 1 }, MediaCodec.Unknown)]
    [Arguments(new byte[] { 2, 1, 1, 7, 8, 9 }, MediaCodec.Vorbis)]
    public async Task Open_VorbisPrivateData_GivesVorbisOnlyWhenTheListIsWhole(byte[] configuration, MediaCodec expected)
    {
        await using var stream = new MemoryStream(MatroskaTestFiles.File(SoundTracks("A_VORBIS", 0, configuration)));
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException(NotMatroska);
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(expected);
    }

    /// <summary>Checks that a file whose segment, and cluster, have no size is read to its end.</summary>
    /// <param name="unknownSegment">Whether the segment has no size.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The built file did not open.</exception>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ReadPacket_ElementsOfUnknownSize_GiveEveryFrame(bool unknownSegment)
    {
        var tracks = SoundTracks(PcmName, PcmBits, []);
        var cluster = MatroskaTestFiles.UnknownSize(MatroskaTestFiles.Cluster, MatroskaTestFiles.Number(MatroskaTestFiles.ClusterTimestamp, 0), Block(0), Block(SecondBlockTime));
        await using var stream = new MemoryStream(unknownSegment ? MatroskaTestFiles.UnknownSizeFile(tracks, cluster) : MatroskaTestFiles.File(tracks, cluster));
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException(NotMatroska);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Length).IsEqualTo(LayoutFrameBytes);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(SecondBlockTime * UnitSeconds).Within(UnitSeconds);
        await Assert.That(container.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks that a cluster whose last element has no size ends the file instead of reading on.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The built file did not open.</exception>
    [Test]
    public async Task ReadPacket_ElementOfUnknownSizeInACluster_EndsTheFile()
    {
        var cluster = MatroskaTestFiles.Element(MatroskaTestFiles.Cluster, MatroskaTestFiles.Number(MatroskaTestFiles.ClusterTimestamp, 0), MatroskaTestFiles.UnknownSize(MatroskaTestFiles.Unknown));
        await using var stream = new MemoryStream(MatroskaTestFiles.File(SoundTracks(PcmName, PcmBits, []), cluster));
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException(NotMatroska);
        await Assert.That(container.ReadPacket(new())).IsFalse();
    }

    /// <summary>Checks that a track with a default duration and a codec delay still opens.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The built file did not open.</exception>
    [Test]
    public async Task Open_TrackWithDurationAndDelay_GivesTheTrack()
    {
        var entry = MatroskaTestFiles.Element(
            TrackEntry,
            MatroskaTestFiles.Number(TrackNumber, SoundNumber),
            MatroskaTestFiles.Number(TrackType, SoundTrackType),
            MatroskaTestFiles.Text(CodecName, PcmName),
            MatroskaTestFiles.Number(DefaultDuration, 1),
            MatroskaTestFiles.Number(CodecDelay, 1),
            MatroskaTestFiles.Number(MatroskaTestFiles.Unknown, 1),
            MatroskaTestFiles.Number(BeforeTrackType, 1),
            MatroskaTestFiles.Number(BeforeCodecName, 1),
            MatroskaTestFiles.Number(BeforeTrackNumber, 1),
            MatroskaTestFiles.Number(AfterAudio, 1),
            MatroskaTestFiles.Number(AfterCodecDelay, 1),
            MatroskaTestFiles.Number(AfterCodecPrivate, 1),
            MatroskaTestFiles.Number(AfterDefaultDuration, 1));
        await using var stream = new MemoryStream(MatroskaTestFiles.File(MatroskaTestFiles.Element(MatroskaTestFiles.Tracks, entry)));
        using var container = MediaContainers.Open(stream);
        await Assert.That(container).IsNotNull();
    }

    /// <summary>Checks that a tracks element or an information element that cannot be read whole means the file is not opened.</summary>
    /// <param name="tracksUnknown">Whether the tracks element has no size.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Open_SmallElementWithoutAUsableSize_IsNotOpened(bool tracksUnknown)
    {
        var entry = MatroskaTestFiles.SoundTrack(SoundNumber, PcmName, SoundChannels, SoundRate, PcmBits, []);
        var element = tracksUnknown ? MatroskaTestFiles.UnknownSize(MatroskaTestFiles.Tracks, entry) : MatroskaTestFiles.OverstatedSize(MatroskaTestFiles.Information, HugeSize, entry);
        await using var stream = new MemoryStream(MatroskaTestFiles.File(element));
        await Assert.That(MediaContainers.Open(stream)).IsNull();
        await Assert.That(stream.Position).IsEqualTo(0);
    }

    /// <summary>Checks that a cluster timestamp with no size, or cut off by the end of the file, is a format error when it is read.</summary>
    /// <param name="timestamp">The timestamp element.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The built file did not open.</exception>
    [Test]
    [MethodDataSource(nameof(BadTimestamps))]
    public async Task ReadPacket_TimestampWithoutItsBytes_ThrowsInvalidData(byte[] timestamp)
    {
        var cluster = MatroskaTestFiles.UnknownSize(MatroskaTestFiles.Cluster, timestamp);
        await using var stream = new MemoryStream(MatroskaTestFiles.UnknownSizeFile(SoundTracks(PcmName, PcmBits, []), cluster));
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException(NotMatroska);
        await Assert.That(() => container.ReadPacket(new())).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a block group gives the block with its duration, marks a block that refers to another as not a key frame, and skips what it does not know.</summary>
    /// <param name="referenced">Whether the group has a reference block.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The built file did not open.</exception>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ReadPacket_BlockGroup_GivesTheBlockWithItsDuration(bool referenced)
    {
        var group = MatroskaTestFiles.Element(
            MatroskaTestFiles.BlockGroup,
            MatroskaTestFiles.Number(MatroskaTestFiles.Unknown, 0),
            MatroskaTestFiles.Element(MatroskaTestFiles.Block, MatroskaTestFiles.BlockContent(SoundNumber, 0, 0, new byte[LayoutFrameBytes])),
            MatroskaTestFiles.Number(MatroskaTestFiles.BlockDuration, GroupDuration),
            referenced ? MatroskaTestFiles.Number(MatroskaTestFiles.ReferenceBlock, 1) : []);
        var cluster = MatroskaTestFiles.Element(MatroskaTestFiles.Cluster, MatroskaTestFiles.Number(MatroskaTestFiles.ClusterTimestamp, 0), group);
        await using var stream = new MemoryStream(MatroskaTestFiles.File(SoundTracks(PcmName, PcmBits, []), cluster));
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException(NotMatroska);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Duration).IsEqualTo(GroupDuration * UnitSeconds).Within(UnitSeconds);
        await Assert.That(packet.IsKey).IsEqualTo(!referenced);
    }

    /// <summary>Makes a tracks element holding one sound track.</summary>
    /// <param name="codec">The codec name.</param>
    /// <param name="bits">The bits of a sample, or 0 to leave it out.</param>
    /// <param name="configuration">The codec private data.</param>
    /// <returns>The tracks element.</returns>
    private static byte[] SoundTracks(string codec, int bits, byte[] configuration) =>
        MatroskaTestFiles.Element(MatroskaTestFiles.Tracks, MatroskaTestFiles.SoundTrack(SoundNumber, codec, SoundChannels, SoundRate, bits, configuration));

    /// <summary>Makes a simple block of the sound track.</summary>
    /// <param name="timestamp">The time from the start of the cluster.</param>
    /// <returns>The block.</returns>
    private static byte[] Block(int timestamp) =>
        MatroskaTestFiles.Element(MatroskaTestFiles.SimpleBlock, MatroskaTestFiles.BlockContent(SoundNumber, timestamp, 0x80, new byte[LayoutFrameBytes]));
}
