// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Builds decoders and packets from hand-made MPEG-4 headers and macroblocks.</summary>
internal static class Mpeg4TestStreams
{
    /// <summary>Gets the track a layer's header configures.</summary>
    /// <param name="layer">The layer.</param>
    /// <returns>The track, carrying the layer header as its configuration.</returns>
    internal static MediaTrack Track(Mpeg4TestLayer layer) =>
        new(0, MediaTrackKind.Video, MediaCodec.Mpeg4Visual, 0, 0, 0, layer.Width, layer.Height, layer.ToBytes());

    /// <summary>Creates the decoder of a layer.</summary>
    /// <param name="layer">The layer.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidOperationException">The decoder does not accept the layer.</exception>
    internal static Mpeg4Decoder Decoder(Mpeg4TestLayer layer) => Mpeg4Decoder.Create(Track(layer)) ?? throw new InvalidOperationException("The layer is not supported.");

    /// <summary>Wraps bytes in a packet.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="time">The presentation time.</param>
    /// <returns>The packet.</returns>
    internal static MediaPacket Packet(byte[] data, double time)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, time, 0, true));
        return packet;
    }

    /// <summary>Decodes one packet.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="data">The packet bytes.</param>
    /// <param name="time">The presentation time.</param>
    /// <returns>The frames the packet produced.</returns>
    internal static List<VideoFrame> Decode(Mpeg4Decoder decoder, byte[] data, double time = 0)
    {
        List<VideoFrame> frames = [];
        decoder.Decode(Packet(data, time), frames);
        return frames;
    }

    /// <summary>Ends a plane's data with stuffing and returns its bytes.</summary>
    /// <param name="bits">The writer after the last macroblock.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Finish(Mpeg4TestBits bits)
    {
        bits.Stuff();
        return bits.ToArray();
    }

    /// <summary>Makes an intra plane from macroblocks.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="plane">The plane header.</param>
    /// <param name="macroblocks">The macroblocks in raster order.</param>
    /// <returns>The packet bytes.</returns>
    internal static byte[] IntraPlane(Mpeg4TestLayer layer, Mpeg4TestPlane plane, params Mpeg4TestIntra[] macroblocks)
    {
        var bits = plane.Begin(layer);
        foreach (var macroblock in macroblocks)
        {
            Mpeg4TestMacroblocks.Intra(bits, macroblock, layer, true);
        }

        return Finish(bits);
    }

    /// <summary>Gets the sample at a position of a frame's luminance plane.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The sample.</returns>
    internal static byte Luma(VideoFrame frame, int x, int y) => frame.Y[(y * frame.Width) + x];
}
