// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Splits a transport stream into the elementary streams of its first program (ISO/IEC 13818-1, 2.4.3).</summary>
internal static class MpegTsDemuxer
{
    /// <summary>The most elementary streams of a program that are read.</summary>
    internal const int MostStreams = 32;

    /// <summary>The packets that must start with the sync byte for the file to be taken as a transport stream.</summary>
    private const int SyncedPackets = 3;

    /// <summary>Gets the bytes every packetized elementary stream packet starts with.</summary>
    private static ReadOnlySpan<byte> StartCodePrefix => [0, 0, 1];

    /// <summary>Reads the elementary streams of the first program.</summary>
    /// <param name="window">The file.</param>
    /// <param name="start">The offset of the first packet.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The streams the program map table lists, in its order, with their payloads.</returns>
    /// <exception cref="InvalidDataException">The file is not a transport stream, or has no program map table.</exception>
    internal static List<MpegTsStreamData> Read(FileWindow window, long start, CancellationToken cancellationToken)
    {
        if (!IsSynced(window, start))
        {
            throw new InvalidDataException("The file is not a transport stream.");
        }

        var mapPacketIdentifier = -1;
        List<MpegTsStreamData>? streams = null;
        for (var offset = start; offset + MpegTsPackets.PacketSize <= window.Length; offset += MpegTsPackets.PacketSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = window.Get(offset, MpegTsPackets.PacketSize);
            packet = packet[..Math.Min(packet.Length, MpegTsPackets.PacketSize)];

            // A packet that has lost the sync byte ends the readable part of a damaged file.
            if (!MpegTsPacketHeader.TryRead(packet, out var header))
            {
                break;
            }

            Route(header, packet[header.PayloadOffset..], offset + header.PayloadOffset, ref mapPacketIdentifier, ref streams);
        }

        return streams ?? throw new InvalidDataException("The transport stream has no program map table.");
    }

    /// <summary>Hands a packet's payload to the program tables or to its elementary stream.</summary>
    /// <param name="header">The packet's header.</param>
    /// <param name="payload">The packet's payload.</param>
    /// <param name="fileOffset">The file offset of the payload.</param>
    /// <param name="mapPacketIdentifier">The packet identifier of the program map table, or -1 until the association table names it.</param>
    /// <param name="streams">The elementary streams, or <see langword="null"/> until the program map table is read.</param>
    private static void Route(
        in MpegTsPacketHeader header,
        ReadOnlySpan<byte> payload,
        long fileOffset,
        ref int mapPacketIdentifier,
        ref List<MpegTsStreamData>? streams)
    {
        if (header.PacketIdentifier == MpegTsProgramTableReader.AssociationPacketIdentifier && header.PayloadStart && mapPacketIdentifier < 0)
        {
            mapPacketIdentifier = MpegTsProgramTableReader.ReadMapPacketIdentifier(payload);
        }
        else if (header.PacketIdentifier == mapPacketIdentifier && header.PayloadStart && streams is null)
        {
            streams = ReadStreams(payload);
        }
        else if (streams is not null && Find(streams, header.PacketIdentifier) is { } data)
        {
            Add(data, header, payload, fileOffset);
        }
    }

    /// <summary>Checks that the first packets start with the sync byte.</summary>
    /// <param name="window">The file.</param>
    /// <param name="start">The offset of the first packet.</param>
    /// <returns>Whether every one of the first packets is whole and synced.</returns>
    private static bool IsSynced(FileWindow window, long start)
    {
        for (var packet = 0; packet < SyncedPackets; packet++)
        {
            var data = window.Get(start + (packet * MpegTsPackets.PacketSize), MpegTsPackets.PacketSize);
            if (data.Length < MpegTsPackets.PacketSize || data[0] != MpegTsPacketHeader.SyncByte)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the program map table and makes a gatherer for each stream it lists.</summary>
    /// <param name="payload">The payload of the packet that starts the table.</param>
    /// <returns>The gatherers in table order, or <see langword="null"/> when the table cannot be read.</returns>
    private static List<MpegTsStreamData>? ReadStreams(ReadOnlySpan<byte> payload)
    {
        Span<MpegTsElementaryStream> listed = stackalloc MpegTsElementaryStream[MostStreams];
        var count = MpegTsProgramTableReader.ReadStreams(payload, listed);
        if (count < 0)
        {
            return null;
        }

        var streams = new List<MpegTsStreamData>(count);
        foreach (var stream in listed[..count])
        {
            // A packet identifier listed twice keeps its first stream.
            if (Find(streams, stream.PacketIdentifier) is null)
            {
                streams.Add(new(stream));
            }
        }

        return streams;
    }

    /// <summary>Finds the stream of a packet identifier; a program has few streams, so a scan is quicker than a table.</summary>
    /// <param name="streams">The streams.</param>
    /// <param name="packetIdentifier">The packet identifier.</param>
    /// <returns>The stream, or <see langword="null"/>.</returns>
    private static MpegTsStreamData? Find(List<MpegTsStreamData> streams, int packetIdentifier)
    {
        foreach (var data in streams)
        {
            if (data.Stream.PacketIdentifier == packetIdentifier)
            {
                return data;
            }
        }

        return null;
    }

    /// <summary>Adds a transport packet's payload to its elementary stream.</summary>
    /// <param name="data">The stream's gatherer.</param>
    /// <param name="header">The transport packet's header.</param>
    /// <param name="payload">The transport packet's payload.</param>
    /// <param name="fileOffset">The file offset of the payload.</param>
    private static void Add(MpegTsStreamData data, in MpegTsPacketHeader header, ReadOnlySpan<byte> payload, long fileOffset)
    {
        if (!header.PayloadStart)
        {
            if (data.IsOpen)
            {
                data.Continue(fileOffset, payload.Length);
            }

            return;
        }

        const int PrefixLength = MpegPacketizedElementaryStreamPayloadHeaders.PacketPrefixLength;
        if (payload.Length < PrefixLength
            || !payload.StartsWith(StartCodePrefix)
            || !MpegPacketizedElementaryStreamPayloadHeaders.TryRead(payload[PrefixLength..], out var packetizedElementaryStream))
        {
            data.Close();
            return;
        }

        var headerLength = PrefixLength + packetizedElementaryStream.PayloadOffset;
        data.Start(fileOffset + headerLength, payload.Length - headerLength, packetizedElementaryStream.PresentationTimestamp, header.RandomAccess);
    }
}
