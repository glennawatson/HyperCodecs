// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Splits an MPEG-1 Systems or MPEG-2 program stream into the elementary streams it carries (ISO/IEC 11172-1 §2.4, ISO/IEC 13818-1 §2.5).</summary>
internal static class MpegProgramDemuxer
{
    /// <summary>The bytes of a start code: the 00 00 01 prefix and the stream identifier.</summary>
    private const int StartCodeLength = 4;

    /// <summary>The bytes of a start code, the stream identifier and the packet length.</summary>
    private const int PacketPrefixLength = MpegPacketizedElementaryStreamPayloadHeaders.PacketPrefixLength;

    /// <summary>The offset of the packet length in the packet prefix.</summary>
    private const int PacketLengthOffset = 4;

    /// <summary>The bits of a sub-stream identifier's byte that a stream key keeps its stream identifier above.</summary>
    private const int KeyShift = 8;

    /// <summary>Gets the bytes every start code begins with.</summary>
    private static ReadOnlySpan<byte> StartCodePrefix => [0, 0, 1];

    /// <summary>Gets the pack start code, which a damaged stream is picked up again at.</summary>
    private static ReadOnlySpan<byte> PackStartCode => [0, 0, 1, MpegProgramStreamIdentifiers.Pack];

    /// <summary>Reads the elementary streams.</summary>
    /// <param name="window">The file.</param>
    /// <param name="start">The offset of the first pack.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The video, MPEG audio and linear PCM streams in the order they first appear, with their payloads. A damaged part of the file
    /// is skipped, and a packet that runs past the end of the file ends the read.
    /// </returns>
    internal static List<MpegTsStreamData> Read(FileWindow window, long start, CancellationToken cancellationToken)
    {
        List<MpegTsStreamData> streams = [];
        Span<byte> mapTypes = stackalloc byte[MpegProgramMap.StreamIdentifierCount];
        var offset = start;
        while (offset >= 0 && offset < window.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            offset = ReadUnit(window, offset, streams, mapTypes);
        }

        // The map can come after the first packets of the streams it lists, so the types are given at the end.
        foreach (var data in streams)
        {
            var packetIdentifier = data.Stream.PacketIdentifier;
            if (packetIdentifier < mapTypes.Length && mapTypes[packetIdentifier] != 0)
            {
                data.SetStreamType(mapTypes[packetIdentifier]);
            }
        }

        return streams;
    }

    /// <summary>Reads the pack, packet or end code at an offset.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the start code.</param>
    /// <param name="streams">The streams so far.</param>
    /// <param name="mapTypes">The stream types the program stream map lists, by stream identifier.</param>
    /// <returns>The offset of the next start code, or -1 when the program has ended.</returns>
    private static long ReadUnit(FileWindow window, long offset, List<MpegTsStreamData> streams, Span<byte> mapTypes)
    {
        var code = window.Get(offset, StartCodeLength);
        if (code.Length < StartCodeLength)
        {
            return -1;
        }

        return code.StartsWith(StartCodePrefix) ? ReadStartCode(window, offset, code[StartCodeLength - 1], streams, mapTypes) : FindPack(window, offset + 1);
    }

    /// <summary>Reads what a start code begins.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the start code.</param>
    /// <param name="identifier">The stream identifier, the fourth byte of the start code.</param>
    /// <param name="streams">The streams so far.</param>
    /// <param name="mapTypes">The stream types the program stream map lists, by stream identifier.</param>
    /// <returns>The offset of the next start code, or -1 when the program has ended.</returns>
    private static long ReadStartCode(FileWindow window, long offset, byte identifier, List<MpegTsStreamData> streams, Span<byte> mapTypes) => identifier switch
    {
        MpegProgramStreamIdentifiers.ProgramEnd => -1,
        MpegProgramStreamIdentifiers.Pack => SkipPack(window, offset),
        < MpegProgramStreamIdentifiers.SystemHeader => FindPack(window, offset + StartCodeLength),
        _ => ReadPacket(window, offset, identifier, streams, mapTypes),
    };

    /// <summary>Steps over a pack header, checking its markers.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the pack start code.</param>
    /// <returns>The offset after the header and its stuffing, or the next pack when the header is invalid.</returns>
    private static long SkipPack(FileWindow window, long offset)
    {
        var length = MpegProgramPackHeader.ReadLength(window.Get(offset, MpegProgramPackHeader.MaximumLength));
        return length > 0 ? offset + length : FindPack(window, offset + StartCodeLength);
    }

    /// <summary>Reads a packet and gathers its payload when it is a stream this library reads.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the packet's start code.</param>
    /// <param name="identifier">The stream identifier.</param>
    /// <param name="streams">The streams so far.</param>
    /// <param name="mapTypes">The stream types the program stream map lists, by stream identifier.</param>
    /// <returns>The offset after the packet, or the next pack when the packet's length runs past the end of the file.</returns>
    private static long ReadPacket(FileWindow window, long offset, byte identifier, List<MpegTsStreamData> streams, Span<byte> mapTypes)
    {
        var prefix = window.Get(offset, PacketPrefixLength);
        if (prefix.Length < PacketPrefixLength)
        {
            return -1;
        }

        var bodyLength = BinaryPrimitives.ReadUInt16BigEndian(prefix[PacketLengthOffset..]);
        var bodyOffset = offset + PacketPrefixLength;
        if (bodyLength > window.Length - bodyOffset)
        {
            return FindPack(window, offset + StartCodeLength);
        }

        if (identifier == MpegProgramStreamIdentifiers.ProgramStreamMap)
        {
            var body = window.Get(bodyOffset, bodyLength);
            MpegProgramMap.ReadTypes(body[..Math.Min(bodyLength, body.Length)], mapTypes);
        }
        else if (MpegProgramStreamIdentifiers.IsVideo(identifier) || MpegProgramStreamIdentifiers.IsAudio(identifier) || identifier == MpegProgramStreamIdentifiers.PrivateStream1)
        {
            AddPayload(window, identifier, bodyOffset, bodyLength, streams);
        }

        return bodyOffset + bodyLength;
    }

    /// <summary>Adds a packet's payload to its stream, starting the stream when it is new.</summary>
    /// <param name="window">The file.</param>
    /// <param name="identifier">The stream identifier.</param>
    /// <param name="bodyOffset">The offset of the bytes after the packet length.</param>
    /// <param name="bodyLength">The packet's length after the packet length field.</param>
    /// <param name="streams">The streams so far.</param>
    private static void AddPayload(FileWindow window, byte identifier, long bodyOffset, int bodyLength, List<MpegTsStreamData> streams)
    {
        var wanted = Math.Min(bodyLength, MpegPacketizedElementaryStreamPayloadHeaders.MaximumHeaderLength + 1);
        var body = window.Get(bodyOffset, wanted);
        body = body[..Math.Min(wanted, body.Length)];

        // A packet with an unreadable header, such as a scrambled one, adds nothing.
        var headerBytes = body[..Math.Min(body.Length, MpegPacketizedElementaryStreamPayloadHeaders.MaximumHeaderLength)];
        if (!MpegPacketizedElementaryStreamPayloadHeaders.TryRead(headerBytes, out var header) || header.PayloadOffset >= bodyLength)
        {
            return;
        }

        int key = identifier;
        var type = MpegProgramStreamIdentifiers.IsVideo(identifier) ? MpegProgramStreamTypes.Unspecified : MpegTsStreamTypes.Mpeg1Audio;
        if (identifier == MpegProgramStreamIdentifiers.PrivateStream1)
        {
            // The payload starts with the sub-stream identifier, which linear PCM keeps as the first byte of its own header. The
            // bytes read hold the longest header and one byte more, and the packet holds a payload byte, so the identifier is there.
            if (!MpegProgramStreamTypes.IsLinearPcm(body[header.PayloadOffset]))
            {
                return;
            }

            key = (identifier << KeyShift) | body[header.PayloadOffset];
            type = MpegProgramStreamTypes.DvdLinearPcm;
        }

        var data = Find(streams, key);
        if (data is null)
        {
            // The stream identifiers bound the streams to 16 video, 32 audio and 8 linear PCM.
            data = new(new(key, type));
            streams.Add(data);
        }

        data.Start(bodyOffset + header.PayloadOffset, bodyLength - header.PayloadOffset, header.PresentationTimestamp, false);
    }

    /// <summary>Finds the stream of a key; a program has few streams, so a scan is quicker than a table.</summary>
    /// <param name="streams">The streams.</param>
    /// <param name="key">The stream identifier, or for linear PCM the stream identifier above the sub-stream identifier.</param>
    /// <returns>The stream, or <see langword="null"/>.</returns>
    private static MpegTsStreamData? Find(List<MpegTsStreamData> streams, int key)
    {
        foreach (var data in streams)
        {
            if (data.Stream.PacketIdentifier == key)
            {
                return data;
            }
        }

        return null;
    }

    /// <summary>Finds the next pack start code, where a damaged stream is picked up again.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">Where to look from.</param>
    /// <returns>The offset of the pack start code, or -1 when no pack follows.</returns>
    private static long FindPack(FileWindow window, long offset)
    {
        while (offset < window.Length)
        {
            var data = window.Get(offset, StartCodeLength);
            var found = data.IndexOf(PackStartCode);
            if (found >= 0)
            {
                return offset + found;
            }

            // The last bytes might begin a start code that the next read completes.
            if (data.Length < StartCodeLength)
            {
                break;
            }

            offset += data.Length - (StartCodeLength - 1);
        }

        return -1;
    }
}
