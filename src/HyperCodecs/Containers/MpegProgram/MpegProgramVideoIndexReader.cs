// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Indexes the video payloads of an MPEG-1 Systems or MPEG-2 Program Stream.</summary>
internal static class MpegProgramVideoIndexReader
{
    /// <summary>The start code after the last pack in a complete program.</summary>
    private const uint EndCode = 0x000001B9;

    /// <summary>The first start code with a packet payload length.</summary>
    private const uint SystemHeaderCode = 0x000001BB;

    /// <summary>The last start code with a packet payload length.</summary>
    private const uint LastPacketCode = 0x000001FF;

    /// <summary>The first and last packet start codes for standard video streams.</summary>
    private const uint FirstVideoCode = 0x000001E0;

    /// <summary>The last standard video stream's packet start code.</summary>
    private const uint LastVideoCode = 0x000001EF;

    /// <summary>Indexes each supported range of packet start codes after the first pack.</summary>
    /// <param name="window">The pooled file window over the program stream.</param>
    /// <param name="offset">Byte offset of the initial program pack header.</param>
    /// <param name="cancellationToken">Cancels the packet index scan.</param>
    /// <returns>An elementary stream segment list for each video stream identifier.</returns>
    /// <exception cref="InvalidDataException">A pack or packet header is incomplete or invalid.</exception>
    internal static Dictionary<uint, List<MpegProgramVideoSegment>> Read(FileWindow window, long offset, CancellationToken cancellationToken)
    {
        Dictionary<uint, List<MpegProgramVideoSegment>> streams = [];
        while (offset < window.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var data = window.Get(offset, sizeof(uint));
            if (data.Length < sizeof(uint))
            {
                throw new InvalidDataException("An MPEG program start code is incomplete.");
            }

            var startCode = BinaryPrimitives.ReadUInt32BigEndian(data);
            if (startCode == EndCode)
            {
                break;
            }

            offset = startCode == MpegProgramPackHeader.StartCode ? SkipPack(window, offset) : ReadPacket(window, offset, startCode, streams);
        }

        return streams;
    }

    /// <summary>Advances past a checked pack header.</summary>
    /// <param name="window">The original program stream.</param>
    /// <param name="offset">The first byte of the pack header.</param>
    /// <returns>The first byte after the header.</returns>
    /// <exception cref="InvalidDataException">The pack header is incomplete or does not have the required markers.</exception>
    private static long SkipPack(FileWindow window, long offset)
    {
        var length = MpegProgramPackHeader.ReadLength(window.Get(offset, MpegProgramPackHeader.MaximumLength));
        return length > 0 ? offset + length : throw new InvalidDataException("An MPEG program pack header is invalid.");
    }

    /// <summary>Reads a packet length and indexes video packet payloads.</summary>
    /// <param name="window">The original program stream.</param>
    /// <param name="offset">The first byte of the packet start code.</param>
    /// <param name="startCode">The packet identifier and prefix.</param>
    /// <param name="streams">The accumulated video payload index for every video track.</param>
    /// <returns>The position of the next pack, packet or end code.</returns>
    /// <exception cref="InvalidDataException">The packet start code or length is invalid.</exception>
    private static long ReadPacket(FileWindow window, long offset, uint startCode, Dictionary<uint, List<MpegProgramVideoSegment>> streams)
    {
        const int PrefixLength = MpegPesPayloadHeaders.PacketPrefixLength;
        var data = window.Get(offset, PrefixLength);
        if (startCode is < SystemHeaderCode or > LastPacketCode || data.Length < PrefixLength)
        {
            throw new InvalidDataException("An MPEG program packet start code is invalid.");
        }

        var bodyLength = BinaryPrimitives.ReadUInt16BigEndian(data[sizeof(uint)..]);
        var bodyOffset = offset + PrefixLength;
        if (bodyLength > window.Length - bodyOffset)
        {
            throw new InvalidDataException("An MPEG program packet extends past the file.");
        }

        if (startCode is >= FirstVideoCode and <= LastVideoCode)
        {
            AppendVideo(window, bodyOffset, bodyLength, startCode, streams);
        }

        return bodyOffset + bodyLength;
    }

    /// <summary>Adds the usable video bytes after their packetized stream header.</summary>
    /// <param name="window">The original program stream.</param>
    /// <param name="offset">The byte after the PES packet length.</param>
    /// <param name="length">The length of the header and elementary payload.</param>
    /// <param name="startCode">The video stream packet start code.</param>
    /// <param name="streams">The accumulated video payload index for every video track.</param>
    /// <exception cref="InvalidDataException">The packet does not contain a valid elementary stream header.</exception>
    private static void AppendVideo(FileWindow window, long offset, int length, uint startCode, Dictionary<uint, List<MpegProgramVideoSegment>> streams)
    {
        var data = window.Get(offset, Math.Min(length, MpegPesPayloadHeaders.MaximumHeaderLength));
        var headerBytes = data[..Math.Min(length, data.Length)];
        if (!MpegPesPayloadHeaders.TryRead(headerBytes, out var header))
        {
            throw new InvalidDataException("An MPEG program video packet has an invalid header.");
        }

        if (header.PayloadOffset == length)
        {
            return;
        }

        ref var segments = ref CollectionsMarshal.GetValueRefOrAddDefault(streams, startCode, out _);
        segments ??= [];
        var videoOffset = segments.Count == 0 ? 0 : segments[^1].VideoEnd;
        segments.Add(new(offset + header.PayloadOffset, videoOffset, length - header.PayloadOffset, header.PresentationTimestamp));
    }
}
