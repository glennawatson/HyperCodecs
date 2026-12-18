// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Writes H.222.0 transport packet headers and packetized elementary stream fragments.</summary>
internal static class MpegTsPackets
{
    /// <summary>The transport packet size in H.222.0 §2.4.3.2.</summary>
    internal const int PacketSize = 188;

    /// <summary>The transport header size excluding any adaptation field.</summary>
    internal const int HeaderSize = 4;

    /// <summary>The program's H.264 and program clock reference packet identifier.</summary>
    internal const int VideoPacketIdentifier = 0x0100;

    /// <summary>The transport header byte with continuity and adaptation control.</summary>
    internal const int ControlOffset = 3;

    /// <summary>Indicates the packet contains payload without an adaptation field.</summary>
    internal const byte PayloadOnly = 0x10;

    /// <summary>The number of 27 MHz ticks per 90 kHz tick, H.222.0 §2.4.3.5.</summary>
    internal const int ClockRatio = 300;

    /// <summary>The available bytes after the fixed transport packet header.</summary>
    private const int PayloadCapacity = PacketSize - HeaderSize;

    /// <summary>The maximum number of complete packets requested from the destination at once.</summary>
    private const int PacketBatchSize = 16;

    /// <summary>The adaptation length byte, flags byte and six program clock reference bytes.</summary>
    private const int ProgramClockReferenceAdaptationSize = 8;

    /// <summary>The minimum adaptation byte count that includes the flags field.</summary>
    private const int AdaptationFlagsSize = 2;

    /// <summary>The transport packet offset of the adaptation flags field.</summary>
    private const int AdaptationFlagsOffset = HeaderSize + 1;

    /// <summary>The transport packet offset of the program clock reference.</summary>
    private const int ProgramClockReferenceOffset = HeaderSize + AdaptationFlagsSize;

    /// <summary>The program clock reference flag in the adaptation field.</summary>
    private const byte ProgramClockReferenceFlag = 0x10;

    /// <summary>The reserved bits between the program clock reference base and extension.</summary>
    private const byte ProgramClockReferenceReserved = 0x7E;

    /// <summary>The shift of the last program clock reference base bit in the fifth byte.</summary>
    private const int ProgramClockReferenceBaseBitShift = 7;

    /// <summary>The bits moved to advance past one wire byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The first transport header byte after the sync byte.</summary>
    private const int PacketIdentifierHighOffset = 1;

    /// <summary>The low transport packet identifier byte.</summary>
    private const int PacketIdentifierLowOffset = 2;

    /// <summary>The H.222.0 transport sync byte.</summary>
    private const byte SyncByte = 0x47;

    /// <summary>The flag for a packet carrying the start of a PSI section or packetized elementary stream packet.</summary>
    private const byte PayloadStart = 0x40;

    /// <summary>Indicates the packet contains both payload and an adaptation field.</summary>
    private const byte AdaptationAndPayload = 0x30;

    /// <summary>The mask for the four-bit continuity counter.</summary>
    private const int ContinuityMask = 0x0F;

    /// <summary>Writes one access unit as one video packetized elementary stream packet, starting in a packet with a program clock reference.</summary>
    /// <param name="annexB">The validated access unit.</param>
    /// <param name="timing">The packetized elementary stream timestamps and program clock reference.</param>
    /// <param name="continuity">The current video continuity counter.</param>
    /// <param name="destination">The output packet writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>The continuity counter for the next video packet.</returns>
    internal static int WriteAccessUnit(ReadOnlySpan<byte> annexB, MpegTsH264Timing timing, int continuity, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var length = WriteFirstPacket(annexB, timing, continuity, destination);
        return WriteContinuation(annexB[length..], NextContinuity(continuity), destination, cancellationToken);
    }

    /// <summary>Writes the fixed H.222.0 §2.4.3.2 packet header.</summary>
    /// <param name="packet">An output packet starting at its sync byte.</param>
    /// <param name="packetIdentifier">The packet identifier.</param>
    /// <param name="start">Whether the payload starts a section or packetized elementary stream packet.</param>
    /// <param name="control">The adaptation and payload flags.</param>
    /// <param name="continuity">The current continuity counter for the packet identifier.</param>
    internal static void WriteHeader(Span<byte> packet, int packetIdentifier, bool start, byte control, int continuity)
    {
        packet[0] = SyncByte;
        packet[PacketIdentifierHighOffset] = (byte)((packetIdentifier >> ByteBits) | (start ? PayloadStart : 0));
        packet[PacketIdentifierLowOffset] = (byte)packetIdentifier;
        packet[ControlOffset] = (byte)(control | continuity);
    }

    /// <summary>Advances the continuity counter of a packet identifier carrying payload.</summary>
    /// <param name="continuity">The current four-bit counter.</param>
    /// <returns>The next four-bit counter.</returns>
    internal static int NextContinuity(int continuity) => (continuity + 1) & ContinuityMask;

    /// <summary>Writes a packet carrying the program clock reference, packetized elementary stream header and the first video bytes.</summary>
    /// <param name="annexB">The complete Annex B access unit.</param>
    /// <param name="timing">Timestamp values for the access unit.</param>
    /// <param name="continuity">The current video continuity counter.</param>
    /// <param name="destination">Receives the packet.</param>
    /// <returns>The number of input bytes consumed.</returns>
    private static int WriteFirstPacket(ReadOnlySpan<byte> annexB, MpegTsH264Timing timing, int continuity, IBufferWriter<byte> destination)
    {
        var headerSize = MpegTsPacketizedElementaryStream.HeaderSize(timing);
        var dataSize = Math.Min(annexB.Length, PayloadCapacity - ProgramClockReferenceAdaptationSize - headerSize);
        var packet = destination.GetSpan(PacketSize)[..PacketSize];
        var payloadStart = PacketSize - dataSize - headerSize;
        WriteHeader(packet, VideoPacketIdentifier, start: true, AdaptationAndPayload, continuity);
        packet[HeaderSize] = (byte)(payloadStart - HeaderSize - 1);
        packet[AdaptationFlagsOffset] = ProgramClockReferenceFlag;
        WriteProgramClockReference(packet[ProgramClockReferenceOffset..], timing.ProgramClockReference);
        packet[(HeaderSize + ProgramClockReferenceAdaptationSize)..payloadStart].Fill(byte.MaxValue);
        MpegTsPacketizedElementaryStream.WriteHeader(packet[payloadStart..], annexB.Length, timing);
        annexB[..dataSize].CopyTo(packet[^dataSize..]);
        destination.Advance(PacketSize);
        return dataSize;
    }

    /// <summary>Writes full payload packets and at most one adaptation-stuffed tail.</summary>
    /// <param name="annexB">The remaining access-unit bytes.</param>
    /// <param name="continuity">The next video continuity counter.</param>
    /// <param name="destination">The output packets.</param>
    /// <param name="cancellationToken">Cancels writing between packets.</param>
    /// <returns>The continuity counter after the emitted packets.</returns>
    private static int WriteContinuation(ReadOnlySpan<byte> annexB, int continuity, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (annexB.Length >= PayloadCapacity)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packets = Math.Min(annexB.Length / PayloadCapacity, PacketBatchSize);
            var payloadBytes = packets * PayloadCapacity;
            var outputBytes = packets * PacketSize;
            continuity = WriteFullPackets(annexB[..payloadBytes], destination.GetSpan(outputBytes)[..outputBytes], continuity);
            destination.Advance(outputBytes);
            annexB = annexB[payloadBytes..];
        }

        if (!annexB.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteTail(annexB, continuity, destination);
            continuity = NextContinuity(continuity);
        }

        return continuity;
    }

    /// <summary>Writes a batch of packets without adaptation or stuffing.</summary>
    /// <param name="payload">The original network abstraction layer bytes for the batch.</param>
    /// <param name="packets">The packet-sized output regions.</param>
    /// <param name="continuity">The next video continuity counter.</param>
    /// <returns>The continuity counter after the batch.</returns>
    private static int WriteFullPackets(ReadOnlySpan<byte> payload, Span<byte> packets, int continuity)
    {
        while (!packets.IsEmpty)
        {
            WriteHeader(packets, VideoPacketIdentifier, start: false, PayloadOnly, continuity);
            payload[..PayloadCapacity].CopyTo(packets[HeaderSize..PacketSize]);
            packets = packets[PacketSize..];
            payload = payload[PayloadCapacity..];
            continuity = NextContinuity(continuity);
        }

        return continuity;
    }

    /// <summary>Writes a nonempty continuation shorter than a full payload.</summary>
    /// <param name="annexB">The final access-unit bytes.</param>
    /// <param name="continuity">The current video continuity counter.</param>
    /// <param name="destination">The output packet.</param>
    private static void WriteTail(ReadOnlySpan<byte> annexB, int continuity, IBufferWriter<byte> destination)
    {
        var packet = destination.GetSpan(PacketSize)[..PacketSize];
        WriteHeader(packet, VideoPacketIdentifier, start: false, AdaptationAndPayload, continuity);
        var payloadStart = PacketSize - annexB.Length;
        packet[HeaderSize] = (byte)(payloadStart - HeaderSize - 1);
        if (payloadStart > AdaptationFlagsOffset)
        {
            packet[AdaptationFlagsOffset] = 0;
            packet[(AdaptationFlagsOffset + 1)..payloadStart].Fill(byte.MaxValue);
        }

        annexB.CopyTo(packet[payloadStart..]);
        destination.Advance(PacketSize);
    }

    /// <summary>Writes the 33-bit clock base and 9-bit extension, H.222.0 §2.4.3.5.</summary>
    /// <param name="destination">The output starting at the program clock reference field.</param>
    /// <param name="clock">The absolute 27 MHz program clock.</param>
    private static void WriteProgramClockReference(Span<byte> destination, long clock)
    {
        var wholeTicks = Math.DivRem(clock, ClockRatio, out var extension);
        BinaryPrimitives.WriteUInt32BigEndian(destination, (uint)(wholeTicks >> 1));
        destination[sizeof(uint)] = (byte)(((wholeTicks & 1) << ProgramClockReferenceBaseBitShift) | ProgramClockReferenceReserved | (extension >> ByteBits));
        destination[sizeof(uint) + 1] = (byte)extension;
    }
}
