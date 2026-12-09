// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Matroska;
using HyperCodecs.Mp4;

namespace HyperCodecs.Tests;

/// <summary>Checks that the video container paths hand off the codec ID and configuration intact.</summary>
public sealed class VideoCodecRoutingTests
{
    /// <summary>The model track's coded width.</summary>
    private const ushort Width = 16;

    /// <summary>The model track's coded height.</summary>
    private const ushort Height = 12;

    /// <summary>Checks visual sample entries and their decoder-specific boxes.</summary>
    /// <param name="sampleType">The sample entry four-character code.</param>
    /// <param name="configurationType">The configuration four-character code.</param>
    /// <param name="codec">The expected decoder routing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments("vp08", "vpcC", MediaCodec.Vp8)]
    [Arguments("vp09", "vpcC", MediaCodec.Vp9)]
    [Arguments("av01", "av1C", MediaCodec.Av1)]
    public async Task Mp4_VisualSampleEntry_ReturnsCodecAndConfiguration(string sampleType, string configurationType, MediaCodec codec)
    {
        const int VideoFields = 78;
        const int WidthAt = 24;
        const int BoxHeader = sizeof(uint) + sizeof(uint);
        const int Start = sizeof(uint) + sizeof(uint);
        const int ConfigurationAt = Start + BoxHeader + VideoFields;
        byte[] payload = [0x81, 0x00, 0x00, 0x00];
        var data = new byte[ConfigurationAt + BoxHeader + payload.Length];
        WriteBoxHeader(data.AsSpan(Start), sampleType, data.Length - Start);
        WriteBoxHeader(data.AsSpan(ConfigurationAt), configurationType, BoxHeader + payload.Length);
        payload.CopyTo(data.AsSpan(ConfigurationAt + BoxHeader));
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(Start + BoxHeader + WidthAt), Width);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(Start + BoxHeader + WidthAt + sizeof(ushort)), Height);

        var track = Mp4SampleEntries.Describe(data, new(Mp4Boxes.Type("stsd"u8), 0, data.Length), Mp4Handlers.Video, 0, 0);
        await Assert.That(track.Codec).IsEqualTo(codec);
        await Assert.That(track.Width).IsEqualTo(Width);
        await Assert.That(track.Height).IsEqualTo(Height);
        await Assert.That(track.Configuration.Span.SequenceEqual(payload)).IsTrue();
    }

    /// <summary>Checks that an mp4v sample entry takes the layer header from its elementary stream descriptor, and is unknown without a matching one.</summary>
    /// <param name="withDescriptor">Whether the entry has an esds box.</param>
    /// <param name="objectType">The object type of the descriptor.</param>
    /// <param name="withInformation">Whether the descriptor holds decoder specific information.</param>
    /// <param name="codec">The expected routing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(true, 0x20, true, MediaCodec.Mpeg4Visual)]
    [Arguments(true, 0x20, false, MediaCodec.Mpeg4Visual)]
    [Arguments(true, 0x40, true, MediaCodec.Unknown)]
    [Arguments(false, 0x20, true, MediaCodec.Unknown)]
    public async Task Mp4_Mpeg4VisualSampleEntry_ReadsTheDecoderSpecificInformation(bool withDescriptor, int objectType, bool withInformation, MediaCodec codec)
    {
        const int StreamExtra = 5;
        const int VideoFields = 78;
        const int BoxHeader = sizeof(uint) + sizeof(uint);
        const int Start = sizeof(uint) + sizeof(uint);
        byte[] information = [1, 2, 3];
        byte[] specific = withInformation ? [0x05, (byte)information.Length, .. information] : [];
        byte[] configuration = [(byte)objectType, 0x11, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, .. specific];
        byte[] stream = [0x03, (byte)(configuration.Length + StreamExtra), 0, 1, 0, 0x04, (byte)configuration.Length, .. configuration];
        byte[] esds = [0, 0, 0, 0, .. stream];
        var length = BoxHeader + VideoFields + (withDescriptor ? BoxHeader + esds.Length : 0);
        var data = new byte[Start + length];
        WriteBoxHeader(data.AsSpan(Start), "mp4v", length);
        if (withDescriptor)
        {
            const int EsdsAt = Start + BoxHeader + VideoFields;
            WriteBoxHeader(data.AsSpan(EsdsAt), "esds", BoxHeader + esds.Length);
            esds.CopyTo(data.AsSpan(EsdsAt + BoxHeader));
        }

        var track = Mp4SampleEntries.Describe(data, new(Mp4Boxes.Type("stsd"u8), 0, data.Length), Mp4Handlers.Video, 0, 0);

        await Assert.That(track.Codec).IsEqualTo(codec);
        await Assert.That(track.Configuration.Span.SequenceEqual(codec == MediaCodec.Mpeg4Visual && withInformation ? information : [])).IsTrue();
    }

    /// <summary>Checks that the decoder factory routes MPEG-4 Part 2 tracks to their decoder and gives nothing for a coding it does not know.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VideoDecoders_Mpeg4VisualTrack_RoutesToTheMpeg4Decoder()
    {
        var layer = new Mpeg4TestLayer { Width = Width, Height = Height, ControlParameters = true, LowDelay = false };
        var track = Mpeg4TestStreams.Track(layer);
        var unknown = track with { Codec = MediaCodec.Unknown };

        using var decoder = VideoDecoders.Create(track);

        await Assert.That(decoder).IsNotNull();
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(1);
        await Assert.That(VideoDecoders.ReorderDepth(unknown)).IsEqualTo(-1);
        await Assert.That(VideoDecoders.Create(unknown)).IsNull();
    }

    /// <summary>Checks Matroska codec IDs and optional or required CodecPrivate data.</summary>
    /// <param name="wireCodec">The codec selected by the Matroska writer.</param>
    /// <param name="codec">The corresponding decoded codec ID.</param>
    /// <param name="configured">Whether to store initialization bytes.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(MatroskaVideoCodec.Vp8, MediaCodec.Vp8, false)]
    [Arguments(MatroskaVideoCodec.Vp9, MediaCodec.Vp9, false)]
    [Arguments(MatroskaVideoCodec.Av1, MediaCodec.Av1, true)]
    public async Task Matroska_CodecIdentifier_PreservesTrackAndPacket(MatroskaVideoCodec wireCodec, MediaCodec codec, bool configured, CancellationToken token)
    {
        byte[] setup = configured ? [0x81, 0x00, 0x00, 0x00] : [];
        byte[] packetBytes = [0x32];
        var encoded = new ArrayBufferWriter<byte>();
        var track = new MatroskaVideoTrack(wireCodec, Width, Height, setup, default);
        MatroskaVideoEncoder.Encode(track, [new(packetBytes, default, true)], encoded, token);
        await using var source = new MemoryStream(encoded.WrittenSpan.ToArray(), false);
        using var container = Required.Value(MediaContainers.Open(source));
        var video = container.Tracks[0];
        var packet = new MediaPacket();
        await Assert.That(video.Codec).IsEqualTo(codec);
        await Assert.That(video.Configuration.Span.SequenceEqual(setup)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.SequenceEqual(packetBytes)).IsTrue();
    }

    /// <summary>Writes an ISO base media box header at the specified location.</summary>
    /// <param name="target">Space for the box size and type.</param>
    /// <param name="type">The four-character box type.</param>
    /// <param name="length">The length including the header.</param>
    private static void WriteBoxHeader(Span<byte> target, string type, int length)
    {
        BinaryPrimitives.WriteInt32BigEndian(target, length);
        _ = Encoding.ASCII.GetBytes(type, target[sizeof(uint)..]);
    }
}
