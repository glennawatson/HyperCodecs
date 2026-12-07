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
    public async Task Matroska_CodecId_PreservesTrackAndPacket(MatroskaVideoCodec wireCodec, MediaCodec codec, bool configured, CancellationToken token)
    {
        byte[] setup = configured ? [0x81, 0x00, 0x00, 0x00] : [];
        byte[] packetBytes = [0x32];
        var encoded = new ArrayBufferWriter<byte>();
        var track = new MatroskaVideoTrack(wireCodec, Width, Height, setup, default);
        MatroskaVideoEncoder.Encode(track, [new(packetBytes, default, true)], encoded, token);
        await using var source = new MemoryStream(encoded.WrittenSpan.ToArray(), false);
        using var container = MediaContainers.Open(source)!;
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
