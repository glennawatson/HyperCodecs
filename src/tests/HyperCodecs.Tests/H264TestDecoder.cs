// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Runs the H.264 decoder over NAL units the tests wrote.</summary>
internal static class H264TestDecoder
{
    /// <summary>The all-ones byte that selects a four-byte length prefix in the decoder configuration.</summary>
    private const byte FourByteLengths = 0xFF;

    /// <summary>The reserved high bits and the count of one SPS in the decoder configuration.</summary>
    private const byte OneSequence = 0xE1;

    /// <summary>The luma lines that each unit of the bottom crop offset removes in 4:2:0 video.</summary>
    private const int CropUnit = 2;

    /// <summary>The count of bytes needed to read profile, flags and level in the SPS.</summary>
    private const int ProfileLength = 3;

    /// <summary>Decodes packets, one picture or part of a picture each, and flushes the decoder.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="packets">The packets: each one is a list of NAL units.</param>
    /// <returns>The pictures the decoder gave, in output order.</returns>
    internal static List<VideoFrame> Decode(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, params byte[][][] packets)
    {
        using var decoder = Create(sequenceParameterSet, pictureParameterSet);
        var output = new List<VideoFrame>();
        var time = 0;
        foreach (var packet in packets)
        {
            decoder.Decode(MakePacket(packet, time), output);
            time++;
        }

        decoder.Flush(output);
        return output;
    }

    /// <summary>Makes a decoder configured with a pair of parameter sets.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The decoder.</returns>
    internal static H264Decoder Create(
        H264TestSequenceParameterSet sequenceParameterSet,
        H264TestPictureParameterSet pictureParameterSet) => H264Decoder.Create(MakeTrack(sequenceParameterSet, pictureParameterSet));

    /// <summary>Makes a track whose configuration holds a pair of parameter sets.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The track.</returns>
    internal static MediaTrack MakeTrack(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet)
    {
        var setBytes = sequenceParameterSet.Build();
        var configuration = new ArrayBufferWriter<byte>();
        configuration.Write([(byte)1]);
        configuration.Write(setBytes.AsSpan(1, ProfileLength));
        configuration.Write([FourByteLengths, OneSequence]);
        WriteSet(configuration, setBytes);
        configuration.Write([(byte)1]);
        WriteSet(configuration, pictureParameterSet.Build());
        return new(
            0,
            MediaTrackKind.Video,
            MediaCodec.H264,
            0,
            0,
            0,
            sequenceParameterSet.Width,
            sequenceParameterSet.Height - (sequenceParameterSet.CropBottom * CropUnit),
            configuration.WrittenMemory);
    }

    /// <summary>Makes a packet of NAL units with four-byte lengths.</summary>
    /// <param name="units">The NAL units.</param>
    /// <param name="time">The presentation time.</param>
    /// <returns>The packet.</returns>
    internal static MediaPacket MakePacket(byte[][] units, double time)
    {
        var data = new ArrayBufferWriter<byte>();
        foreach (var unit in units)
        {
            BinaryPrimitives.WriteInt32BigEndian(data.GetSpan(sizeof(int)), unit.Length);
            data.Advance(sizeof(int));
            data.Write(unit);
        }

        var packet = new MediaPacket();
        data.WrittenSpan.CopyTo(packet.Begin(0, data.WrittenCount, time, 0, isKey: true));
        return packet;
    }

    /// <summary>Makes one packet for each picture of a clip, timed by its index.</summary>
    /// <param name="pictures">The NAL units of each picture.</param>
    /// <returns>The packets.</returns>
    internal static MediaPacket[] MakePackets(IReadOnlyList<byte[][]> pictures)
    {
        var packets = new MediaPacket[pictures.Count];
        for (var index = 0; index < packets.Length; index++)
        {
            packets[index] = MakePacket(pictures[index], index);
        }

        return packets;
    }

    /// <summary>Hands every picture back to the decoder and empties the list, so later pictures reuse their samples.</summary>
    /// <param name="decoder">The decoder that made the pictures.</param>
    /// <param name="frames">The pictures, which are not used again.</param>
    internal static void Recycle(VideoDecoder decoder, List<VideoFrame> frames)
    {
        foreach (var frame in frames)
        {
            decoder.Recycle(frame);
        }

        frames.Clear();
    }

    /// <summary>Appends a length-prefixed parameter set to the decoder configuration.</summary>
    /// <param name="configuration">The decoder configuration being written.</param>
    /// <param name="set">The parameter set.</param>
    private static void WriteSet(ArrayBufferWriter<byte> configuration, ReadOnlySpan<byte> set)
    {
        BinaryPrimitives.WriteUInt16BigEndian(configuration.GetSpan(sizeof(ushort)), (ushort)set.Length);
        configuration.Advance(sizeof(ushort));
        configuration.Write(set);
    }
}
