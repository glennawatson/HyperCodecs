// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.H265;
using HyperCodecs.Platform.Video;

namespace HyperCodecs.Tests;

/// <summary>Builds the tracks and packets the VA-API decoder tests feed to the decoders.</summary>
internal static class VaTestStreams
{
    /// <summary>The H.264 file the tests take a decoder configuration from.</summary>
    internal const string H264File = "h264-intra-baseline.mp4";

    /// <summary>The H.265 file the tests take a decoder configuration from.</summary>
    internal const string H265File = "h265-intra.mp4";

    /// <summary>The bytes of a NAL unit length in the packets the tests build.</summary>
    private const int LengthBytes = 4;

    /// <summary>Makes a picture parameter set with otherwise neutral settings for a buffer layout test.</summary>
    /// <param name="tiles">The number and spacing of tiles.</param>
    /// <returns>The picture parameter set.</returns>
    internal static H265PictureParameterSet PictureParameters(H265TileSpec tiles)
    {
        const int TransformSkipLog2 = 2;
        H265PictureParameterSetRange range = new(TransformSkipLog2, false, false, 0, [], [], 0, 0);
        return new(0, 0, default, 0, 1, 1, default, tiles, default, null, 1, range);
    }

    /// <summary>Opens a fixture and gives its first video track.</summary>
    /// <param name="file">The fixture's file name.</param>
    /// <returns>The track.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    internal static MediaTrack VideoTrack(string file)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", file)) ?? throw new InvalidDataException($"{file} did not open.");
        return container.Tracks[container.FindTrack(MediaTrackKind.Video)];
    }

    /// <summary>Decodes every picture of a fixture's first video track.</summary>
    /// <param name="file">The fixture's file name.</param>
    /// <param name="decoder">The decoder for the track.</param>
    /// <returns>The pictures, in output order.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    internal static List<VideoFrame> DecodeAll(string file, VideoDecoder decoder)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", file)) ?? throw new InvalidDataException($"{file} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        var frames = new List<VideoFrame>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == index)
            {
                decoder.Decode(packet, frames);
            }
        }

        decoder.Flush(frames);
        return frames;
    }

    /// <summary>Builds a packet that holds the parameter sets of a track's configuration and a supplemental enhancement information unit, with no picture.</summary>
    /// <param name="track">The H.264 or H.265 track.</param>
    /// <param name="supplemental">The unit that follows the parameter sets.</param>
    /// <returns>The bytes, with a four byte length in front of each unit.</returns>
    internal static byte[] ParameterSetPacket(MediaTrack track, ReadOnlySpan<byte> supplemental)
    {
        var stream = new ArrayBufferWriter<byte>();
        _ = AnnexB.WriteParameterSets(track.Codec, track.Configuration.Span, stream);
        var units = new List<Range>();
        AnnexB.ListUnits(stream.WrittenSpan, units);
        var packet = new ArrayBufferWriter<byte>();
        foreach (var unit in units)
        {
            Append(packet, stream.WrittenSpan[unit]);
        }

        Append(packet, supplemental);
        return packet.WrittenSpan.ToArray();
    }

    /// <summary>Copies bytes into a packet in a form the decoders accept: a four byte length, then the unit.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="unit">The unit.</param>
    private static void Append(ArrayBufferWriter<byte> packet, ReadOnlySpan<byte> unit)
    {
        var span = packet.GetSpan(LengthBytes + unit.Length);
        BinaryPrimitives.WriteUInt32BigEndian(span, (uint)unit.Length);
        unit.CopyTo(span[LengthBytes..]);
        packet.Advance(LengthBytes + unit.Length);
    }
}
