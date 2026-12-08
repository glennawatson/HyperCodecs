// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Checks that an MP4 track of MPEG audio is named by the layer in its first sample.</summary>
public sealed class Mp4MpegAudioLayersTests
{
    /// <summary>The bytes of the damage to the header of a sample.</summary>
    private const int HeaderLength = 4;

    /// <summary>The bytes from the "stco" tag to the first chunk offset: the tag, the version and flags, and the entry count.</summary>
    private const int ChunkOffsetEntryDistance = 12;

    /// <summary>The bytes of the file left after the offset of the first sample, which are too few for a header.</summary>
    private const int ShortRead = 2;

    /// <summary>The sync byte of an MPEG audio header.</summary>
    private const byte SyncByte = 0xFF;

    /// <summary>Checks that a layer 3 track stays layer 3 and a layer 2 track becomes MP2.</summary>
    /// <param name="name">The fixture.</param>
    /// <param name="codec">The expected codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mp3-stereo-44100.mp4", MediaCodec.Mp3)]
    [Arguments("mp4-mp2-stereo.mp4", MediaCodec.Mp2)]
    public async Task Open_NamesTheCodecByTheLayerOfTheFirstSample(string name, MediaCodec codec)
    {
        using var container = MpegAudioTestFiles.Open(name);

        await Assert.That(container.Tracks[0].Codec).IsEqualTo(codec);
    }

    /// <summary>Checks that a track whose samples lie past the end of the file is left as the sample entry named it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_SamplesPastTheEndOfTheFile_KeepTheEntrysCodec()
    {
        var file = await File.ReadAllBytesAsync(MpegAudioTestFiles.PathOf("mp3-stereo-44100.mp4"));
        var table = file.AsSpan().IndexOf("stco"u8);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(table + ChunkOffsetEntryDistance), (uint)(file.Length - ShortRead));
        using var container = MediaContainers.Open(new MemoryStream(file));

        await Assert.That(container).IsNotNull();
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(MediaCodec.Mp3);
    }

    /// <summary>Checks that a track whose first sample has no header is left as the sample entry named it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_FirstSampleWithoutAHeader_KeepsTheEntrysCodec()
    {
        var file = await File.ReadAllBytesAsync(MpegAudioTestFiles.PathOf("mp3-stereo-44100.mp4"));
        var first = Array.IndexOf(file, SyncByte);
        while (first >= 0 && !HyperCodecs.Mp3.Mp3FrameHeader.TryParse(file.AsSpan(first), out _))
        {
            first = Array.IndexOf(file, SyncByte, first + 1);
        }

        file.AsSpan(first, HeaderLength).Clear();
        using var container = MediaContainers.Open(new MemoryStream(file));

        await Assert.That(container).IsNotNull();
        await Assert.That(Required.Value(container).Tracks[0].Codec).IsEqualTo(MediaCodec.Mp3);
    }
}
