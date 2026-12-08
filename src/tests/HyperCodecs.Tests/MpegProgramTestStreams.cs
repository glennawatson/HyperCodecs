// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds the pieces of MPEG-1 Systems and MPEG-2 program streams that the tests put together.</summary>
internal static class MpegProgramTestStreams
{
    /// <summary>The stream identifier of the first video stream.</summary>
    internal const byte VideoIdentifier = 0xE0;

    /// <summary>The stream identifier of the second video stream.</summary>
    internal const byte SecondVideoIdentifier = 0xE1;

    /// <summary>The stream identifier of the first audio stream.</summary>
    internal const byte AudioIdentifier = 0xC0;

    /// <summary>The stream identifier of private stream 1.</summary>
    internal const byte PrivateStream1 = 0xBD;

    /// <summary>The stream identifier of the padding stream.</summary>
    internal const byte PaddingIdentifier = 0xBE;

    /// <summary>The stream identifier of private stream 2.</summary>
    internal const byte PrivateStream2 = 0xBF;

    /// <summary>The stream identifier of the system header.</summary>
    internal const byte SystemHeaderIdentifier = 0xBB;

    /// <summary>The stream identifier of the program stream map.</summary>
    internal const byte MapIdentifier = 0xBC;

    /// <summary>The stream identifier of the program stream directory, which this library skips.</summary>
    internal const byte DirectoryIdentifier = 0xFF;

    /// <summary>The stream identifier of an entitlement control message packet, which this library skips.</summary>
    internal const byte EntitlementControlMessageIdentifier = 0xF0;

    /// <summary>The stream identifier of an extension stream, which this library skips.</summary>
    internal const byte ExtensionIdentifier = 0xFD;

    /// <summary>The stream type of MPEG-1 video.</summary>
    internal const int Mpeg1VideoType = 0x01;

    /// <summary>The stream type of MPEG-2 video.</summary>
    internal const int Mpeg2VideoType = 0x02;

    /// <summary>The stream type of MPEG-1 audio.</summary>
    internal const int Mpeg1AudioType = 0x03;

    /// <summary>The stream type of MPEG-4 part 2 video, which no decoder here reads.</summary>
    internal const int Mpeg4VideoType = 0x10;

    /// <summary>The stream type of H.264 video.</summary>
    internal const int H264Type = 0x1B;

    /// <summary>The bytes of a start code before its packet length.</summary>
    internal const int StartCodeLength = 4;

    /// <summary>The bytes of an MPEG-2 pack header without stuffing.</summary>
    internal const int Mpeg2PackLength = 14;

    /// <summary>The bits a byte holds.</summary>
    internal const int ByteBits = 8;

    /// <summary>The first byte of a linear PCM payload: the first sub-stream identifier.</summary>
    internal const byte LinearPcmSubStream = 0xA0;

    /// <summary>The format byte of 16-bit samples at 48 kHz, in one channel.</summary>
    internal const byte Mono16Bit48000 = 0x00;

    /// <summary>The bytes of a linear PCM header.</summary>
    internal const int LinearPcmHeaderLength = 7;

    /// <summary>The offset of the format byte in a linear PCM header.</summary>
    internal const int LinearPcmFormatAt = 5;

    /// <summary>The marker bit that ends each part of a timestamp.</summary>
    private const int Marker = 1;

    /// <summary>The shift of the top three bits of a 33-bit timestamp.</summary>
    private const int TopShift = 30;

    /// <summary>The shift of the second part of a timestamp.</summary>
    private const int SecondShift = 22;

    /// <summary>The shift of the third part of a timestamp.</summary>
    private const int ThirdShift = 15;

    /// <summary>The shift of the fourth part of a timestamp.</summary>
    private const int FourthShift = 7;

    /// <summary>The mask of the top three bits.</summary>
    private const int TopMask = 0x07;

    /// <summary>The mask of a 7-bit part of a timestamp.</summary>
    private const int SevenBitMask = 0x7F;

    /// <summary>The prefix of a presentation timestamp in a timestamp field.</summary>
    private const int PresentationPrefix = 0x20;

    /// <summary>The bytes a timestamp takes.</summary>
    private const int TimestampLength = 5;

    /// <summary>The first byte after the start code of an MPEG-2 packet's flags: the marker bits.</summary>
    private const byte Mpeg2FlagsMarker = 0x80;

    /// <summary>The second flags byte when a presentation timestamp follows.</summary>
    private const byte PresentationFlag = 0x80;

    /// <summary>The MPEG-1 packet byte that says neither timestamp follows.</summary>
    private const byte NoMpeg1Timestamp = 0x0F;

    /// <summary>The first byte of an MPEG-1 decoder buffer field.</summary>
    private const byte BufferFieldFirst = 0x60;

    /// <summary>The map flags byte: this map is in force, with a version.</summary>
    private const byte CurrentMap = 0xE1;

    /// <summary>The map flags byte of a map for the next program, which is not yet in force.</summary>
    private const byte NextMap = 0x61;

    /// <summary>The byte after the flags of a map.</summary>
    private const byte MapMarker = 0xFF;

    /// <summary>The bytes of the check at the end of a map.</summary>
    private const int MapCheckLength = 4;

    /// <summary>The length of the filler bytes of a system header.</summary>
    private const int SystemHeaderBody = 6;

    /// <summary>Makes a pack header.</summary>
    /// <param name="mpeg2">Whether it is an MPEG-2 header; otherwise an MPEG-1 one.</param>
    /// <param name="stuffing">The stuffing bytes after an MPEG-2 header.</param>
    /// <returns>The header.</returns>
    internal static byte[] Pack(bool mpeg2, int stuffing)
    {
        if (!mpeg2)
        {
            return [0x00, 0x00, 0x01, 0xBA, 0x21, 0x00, 0x01, 0x00, 0x01, 0x80, 0x00, 0x01];
        }

        byte[] header = [0x00, 0x00, 0x01, 0xBA, 0x44, 0x00, 0x04, 0x00, 0x04, 0x01, 0x86, 0x66, 0xCF, (byte)(0xF8 | stuffing)];
        return [.. header, .. Enumerable.Repeat(byte.MaxValue, stuffing)];
    }

    /// <summary>Makes an MPEG-2 pack header with no stuffing.</summary>
    /// <returns>The header.</returns>
    internal static byte[] Pack() => Pack(true, 0);

    /// <summary>Makes the program end code.</summary>
    /// <returns>The code.</returns>
    internal static byte[] End() => [0x00, 0x00, 0x01, 0xB9];

    /// <summary>Makes a packet from its stream identifier and the bytes after the length.</summary>
    /// <param name="identifier">The stream identifier.</param>
    /// <param name="body">The bytes after the packet length.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Packet(byte identifier, ReadOnlySpan<byte> body) => [0x00, 0x00, 0x01, identifier, (byte)(body.Length >> ByteBits), (byte)body.Length, .. body];

    /// <summary>Makes an MPEG-2 packetized elementary stream packet.</summary>
    /// <param name="identifier">The stream identifier.</param>
    /// <param name="presentationTimestamp">The 90 kHz presentation time, or <see langword="null"/> for none.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The packet.</returns>
    internal static byte[] PacketizedElementaryStream(byte identifier, long? presentationTimestamp, ReadOnlySpan<byte> payload)
    {
        var stamp = presentationTimestamp is { } time ? Timestamp(time, PresentationPrefix) : Array.Empty<byte>();
        return Packet(identifier, [Mpeg2FlagsMarker, stamp.Length == 0 ? (byte)0 : PresentationFlag, (byte)stamp.Length, .. stamp, .. payload]);
    }

    /// <summary>Makes an MPEG-1 packet, which has stuffing bytes and an optional decoder buffer field before its timestamp.</summary>
    /// <param name="identifier">The stream identifier.</param>
    /// <param name="presentationTimestamp">The 90 kHz presentation time, or <see langword="null"/> for none.</param>
    /// <param name="stuffing">The stuffing bytes at the start.</param>
    /// <param name="bufferField">Whether to include a decoder buffer size field.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Mpeg1Packet(byte identifier, long? presentationTimestamp, int stuffing, bool bufferField, ReadOnlySpan<byte> payload)
    {
        var stamp = presentationTimestamp is { } time ? Timestamp(time, PresentationPrefix) : new[] { NoMpeg1Timestamp };
        var buffer = bufferField ? new byte[] { BufferFieldFirst, 0x00 } : Array.Empty<byte>();
        return Packet(identifier, [.. Enumerable.Repeat(byte.MaxValue, stuffing), .. buffer, .. stamp, .. payload]);
    }

    /// <summary>Makes a program stream map.</summary>
    /// <param name="streams">The streams it lists.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Map(params MpegProgramTestStream[] streams) => Map(CurrentMap, streams);

    /// <summary>Makes a program stream map that is not yet in force.</summary>
    /// <param name="streams">The streams it lists.</param>
    /// <returns>The packet.</returns>
    internal static byte[] NextMapOf(params MpegProgramTestStream[] streams) => Map(NextMap, streams);

    /// <summary>Makes a packet of filler bytes for the padding stream.</summary>
    /// <param name="length">The bytes after the packet length.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Padding(int length) => Packet(PaddingIdentifier, Enumerable.Repeat(byte.MaxValue, length).ToArray());

    /// <summary>Makes a system header.</summary>
    /// <returns>The packet, with filler for its fields, which readers skip.</returns>
    internal static byte[] SystemHeader() => Packet(SystemHeaderIdentifier, new byte[SystemHeaderBody]);

    /// <summary>Makes a payload of linear PCM: its header and samples.</summary>
    /// <param name="format">The format byte: quantization, sample rate and channels.</param>
    /// <param name="samples">The sample bytes, as they are in a program stream: big-endian.</param>
    /// <returns>The payload.</returns>
    internal static byte[] LinearPcm(byte format, ReadOnlySpan<byte> samples) => [LinearPcmSubStream, 0x00, 0x00, 0x00, 0x00, format, 0x00, .. samples];

    /// <summary>Joins parts into a file.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The file.</returns>
    internal static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Gets the packets of one track of a fixture, as the container reads them.</summary>
    /// <param name="fixture">The fixture name, without its extension.</param>
    /// <param name="track">The track.</param>
    /// <returns>Each packet's bytes, in order.</returns>
    internal static List<byte[]> TrackPackets(string fixture, int track)
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{fixture}.mpg")));
        var packets = new List<byte[]>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == track)
            {
                packets.Add(packet.Data.ToArray());
            }
        }

        return packets;
    }

    /// <summary>Makes a five byte timestamp field.</summary>
    /// <param name="ticks">The 33-bit time.</param>
    /// <param name="prefix">The four bit prefix, in the top of the first byte.</param>
    /// <returns>The field.</returns>
    private static byte[] Timestamp(long ticks, int prefix) =>
    [
        (byte)(prefix | (int)(((ticks >> TopShift) & TopMask) << 1) | Marker),
        (byte)(ticks >> SecondShift),
        (byte)((int)(((ticks >> ThirdShift) & SevenBitMask) << 1) | Marker),
        (byte)(ticks >> FourthShift),
        (byte)((int)((ticks & SevenBitMask) << 1) | Marker),
    ];

    /// <summary>Makes a program stream map with a flags byte.</summary>
    /// <param name="flags">The first byte of the map.</param>
    /// <param name="streams">The streams it lists.</param>
    /// <returns>The packet.</returns>
    private static byte[] Map(byte flags, MpegProgramTestStream[] streams)
    {
        var entries = streams.SelectMany(static stream => new byte[] { (byte)stream.StreamType, stream.StreamIdentifier, 0x00, 0x00 }).ToArray();
        var entriesLength = new[] { (byte)(entries.Length >> ByteBits), (byte)entries.Length };
        return Packet(MapIdentifier, [flags, MapMarker, 0x00, 0x00, .. entriesLength, .. entries, .. new byte[MapCheckLength]]);
    }
}
