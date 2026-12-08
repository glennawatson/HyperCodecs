// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.ScreenVideo;

namespace HyperCodecs.Tests;

/// <summary>Checks that Flash Video files carrying Screen Video give tracks the decoder reads.</summary>
public sealed class FlvScreenVideoTests
{
    /// <summary>The side of a picture of one block.</summary>
    private const int Side = 16;

    /// <summary>The video tag byte of a version 1 key frame.</summary>
    private const byte VersionOneKey = 0x13;

    /// <summary>The video tag byte of a version 2 key frame.</summary>
    private const byte VersionTwoKey = 0x16;

    /// <summary>The value of the colour bytes of the test picture.</summary>
    private const byte Value = 0x55;

    /// <summary>Checks that the track names its codec and gets its size from the first picture's header, and that the decoder it makes reads the picture.</summary>
    /// <param name="tag">The video tag byte.</param>
    /// <param name="codec">The codec the track must name.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file did not open or the track has no decoder.</exception>
    [Test]
    [Arguments(VersionOneKey, MediaCodec.ScreenVideo)]
    [Arguments(VersionTwoKey, MediaCodec.ScreenVideo2)]
    public async Task Open_ScreenVideoFile_GivesTrackAndDecoder(byte tag, MediaCodec codec)
    {
        var isVersionTwo = codec == MediaCodec.ScreenVideo2;
        var header = isVersionTwo ? ScreenVideoPackets.HeaderVersionTwo(Side, Side, Side, Side, 0) : ScreenVideoPackets.Header(Side, Side, Side, Side);
        var pixels = ScreenVideoPackets.Compress(ScreenVideoPackets.Solid(Side, Side, Value, Value, Value));
        var block = isVersionTwo ? ScreenVideoPackets.BlockVersionTwo(0, [], pixels) : ScreenVideoPackets.Block(pixels);
        var file = new FlvTestFile().Tag(FlvTestFile.VideoType, 0, [tag, .. header, .. block]);
        using var container = file.Open() ?? throw new InvalidOperationException("The file did not open.");
        var track = container.Tracks.Single();
        await Assert.That(track.Codec).IsEqualTo(codec);
        await Assert.That(track.Width).IsEqualTo(Side);
        await Assert.That(track.Height).IsEqualTo(Side);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(0);
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidOperationException("The track has no decoder.");
        var packet = new MediaPacket();
        var frames = new List<VideoFrame>();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        decoder.Decode(packet, frames);
        await Assert.That(frames.Single().Width).IsEqualTo(Side);
    }

    /// <summary>Checks that a first picture too short to hold its header leaves the track without a size and the decoder still made.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The file did not open.</exception>
    [Test]
    public async Task Open_ScreenVideoFileWithAShortFirstPicture_GivesNoSize()
    {
        var file = new FlvTestFile().Tag(FlvTestFile.VideoType, 0, [VersionTwoKey, 0x00]);
        using var container = file.Open() ?? throw new InvalidOperationException("The file did not open.");
        await Assert.That(container.Tracks.Single().Width).IsEqualTo(0);
        await Assert.That(VideoDecoders.Create(container.Tracks.Single())).IsNotNull();
    }

    /// <summary>Checks the creation of a decoder for a track that holds another coding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_AnotherCodec_GivesNoScreenVideoDecoder()
    {
        MediaTrack track = new(0, MediaTrackKind.Video, MediaCodec.Text, 0, 0, 0, Side, Side, default);
        await Assert.That(ScreenVideoDecoder.Create(track)).IsNull();
        await Assert.That(ScreenVideoDecoder.ReorderDepth(track)).IsEqualTo(-1);
    }
}
