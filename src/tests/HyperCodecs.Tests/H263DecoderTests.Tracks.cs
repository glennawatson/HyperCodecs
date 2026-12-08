// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks how the H.263 decoder treats the track description.</summary>
public sealed partial class H263DecoderTests
{
    /// <summary>The byte of the track configuration that holds the profile.</summary>
    private const int ProfileByte = 6;

    /// <summary>The width of a QCIF picture.</summary>
    private const int QcifWidth = 176;

    /// <summary>The height of a QCIF picture.</summary>
    private const int QcifHeight = 144;

    /// <summary>The width of a CIF picture.</summary>
    private const int CifWidth = 352;

    /// <summary>The height of a CIF picture.</summary>
    private const int CifHeight = 288;

    /// <summary>The quantizer of the pictures written by the track tests.</summary>
    private const int TrackQuantizer = 6;

    /// <summary>A profile number above the last one in Annex X.</summary>
    private const byte UnknownProfile = H263Format.HighestAnnexXProfile + 1;

    /// <summary>Checks that tracks with a size or a configuration the decoder cannot use are not given a decoder.</summary>
    /// <param name="sorenson">Whether the track is a Sorenson Spark track.</param>
    /// <param name="configurationLength">The bytes of configuration.</param>
    /// <param name="profile">The profile byte, if the configuration is long enough to hold one.</param>
    /// <param name="width">The track width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, 0, (byte)0, 0)]
    [Arguments(false, 0, (byte)0, 0)]
    [Arguments(false, ProfileByte, (byte)0, QcifWidth)]
    [Arguments(false, ProfileByte + 1, UnknownProfile, QcifWidth)]
    public async Task Create_TrackTheDecoderCannotUse_GivesNoDecoder(bool sorenson, int configurationLength, byte profile, int width)
    {
        var configuration = new byte[configurationLength];
        if (configurationLength > ProfileByte)
        {
            configuration[ProfileByte] = profile;
        }

        var track = new MediaTrack(0, MediaTrackKind.Video, sorenson ? MediaCodec.SorensonSpark : MediaCodec.H263, 0, 0, 0, width, QcifHeight, configuration);
        await Assert.That(VideoDecoders.Create(track)).IsNull();
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(-1);
    }

    /// <summary>Checks that a picture larger than the size in the track configuration is refused.</summary>
    /// <param name="cancellationToken">Cancels writing the picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The decoder was not made.</exception>
    [Test]
    public async Task Decode_PictureLargerThanTheTrack_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, QcifWidth, QcifHeight, new byte[ProfileByte + 1]);
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidOperationException("No H.263 decoder.");
        var destination = new ArrayBufferWriter<byte>();
        _ = new H263Encoder(CifWidth, CifHeight, TrackQuantizer).Encode(new(CifWidth, CifHeight, 0), true, destination, cancellationToken);
        var packet = new MediaPacket();
        destination.WrittenSpan.CopyTo(packet.Begin(0, destination.WrittenCount, 0D, 0D, true));
        List<VideoFrame> output = [];
        await Assert.That(() => decoder.Decode(packet, output)).Throws<InvalidDataException>();
    }
}
