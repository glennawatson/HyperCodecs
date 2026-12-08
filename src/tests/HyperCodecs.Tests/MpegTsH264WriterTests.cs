// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Tests;

/// <summary>Checks H.222.0 packet framing and lossless carriage of Annex B bytes.</summary>
public sealed class MpegTsH264WriterTests
{
    /// <summary>The number of bytes in a transport packet.</summary>
    private const int PacketSize = 188;

    /// <summary>The first output packet containing packetized elementary stream bytes.</summary>
    private const int FirstPacketizedElementaryStreamOffset = PacketSize + PacketSize;

    /// <summary>The packet prefix preceding section bytes.</summary>
    private const int SectionOffset = 5;

    /// <summary>The mask for the 12-bit section length.</summary>
    private const int SectionLengthMask = 0x0FFF;

    /// <summary>The clock rate ratio between program clock reference and presentation timestamp.</summary>
    private const int ProgramClockReferenceRatio = 300;

    /// <summary>The packetized elementary stream bytes before the optional timestamp fields.</summary>
    private const int FixedPacketizedElementaryStreamHeaderSize = 9;

    /// <summary>The number of bytes in one timestamp field.</summary>
    private const int TimestampSize = 5;

    /// <summary>The modulus for program clock reference base, presentation timestamp and decoding timestamp.</summary>
    private const long TimestampCycle = 1L << 33;

    /// <summary>Checks exact program association table, program map table, cyclic redundancy check residues, program clock reference and the aligned packetized elementary stream header.</summary>
    /// <param name="cancellationToken">Cancels transport packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAccessUnit_ShortInput_WritesExactTablesAndPacketizedElementaryStream(CancellationToken cancellationToken)
    {
        const int SmallAccessUnitSize = 11;
        const int ProgramPacketCount = 3;
        const int ProgramClockReferenceFixedEnd = 12;
        const int PayloadOffset = 163;
        const int PresentationTimestamp = 90_000;
        const int ProgramClockReference = 150;
        const string Association = "474000100000B00D0001C100000001F000";
        const string Map = "475000100002B0160001C10000E100F0001BE100F0042A027E1F";
        const string Video = "474100309E10000000007E96";
        const string PacketizedElementaryStream = "000001E00013848005210005BF21";
        var accessUnit = CreateAccessUnit(SmallAccessUnitSize);
        var output = new ArrayBufferWriter<byte>();
        var writer = new MpegTsH264Writer(output);
        writer.WriteAccessUnit(accessUnit, new(PresentationTimestamp, PresentationTimestamp, ProgramClockReference), cancellationToken);

        var packets = output.WrittenMemory;
        await Assert.That(packets.Length).IsEqualTo(ProgramPacketCount * PacketSize);
        await Assert.That(Convert.ToHexString(packets.Span[..(Association.Length / sizeof(ushort))])).IsEqualTo(Association);
        await Assert.That(Convert.ToHexString(packets.Span.Slice(PacketSize, Map.Length / sizeof(ushort)))).IsEqualTo(Map);
        await Assert.That(CheckSectionCyclicRedundancyCheck(packets.Span[..PacketSize])).IsTrue();
        await Assert.That(CheckSectionCyclicRedundancyCheck(packets.Span.Slice(PacketSize, PacketSize))).IsTrue();
        await Assert.That(Convert.ToHexString(packets.Span.Slice(FirstPacketizedElementaryStreamOffset, ProgramClockReferenceFixedEnd))).IsEqualTo(Video);
        var stuffing = packets.Span[(FirstPacketizedElementaryStreamOffset + ProgramClockReferenceFixedEnd)..(FirstPacketizedElementaryStreamOffset + PayloadOffset)];
        await Assert.That(stuffing.IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
        var header = packets.Span.Slice(FirstPacketizedElementaryStreamOffset + PayloadOffset, PacketizedElementaryStream.Length / sizeof(ushort));
        await Assert.That(Convert.ToHexString(header)).IsEqualTo(PacketizedElementaryStream);
        await Assert.That(packets.Span[^SmallAccessUnitSize..].SequenceEqual(accessUnit)).IsTrue();
    }

    /// <summary>Verifies all stuffing boundary cases and a packetized elementary stream larger than its 16-bit length field.</summary>
    /// <param name="size">The access-unit byte length.</param>
    /// <param name="cancellationToken">Cancels transport packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(157)] // Fills the first packet with both timestamps and program clock reference.
    [Arguments(158)] // One byte in the continuation.
    [Arguments(340)] // Leaves a zero-length adaptation field.
    [Arguments(341)] // Fills the continuation without an adaptation field.
    [Arguments(65_522)] // Maximum explicitly signalled packetized elementary stream length with both timestamps.
    [Arguments(65_523)] // First packetized elementary stream that needs an unbounded length.
    public async Task WriteAccessUnit_WrappedClockAndSplitPayload_PreservesEveryByte(int size, CancellationToken cancellationToken)
    {
        const int DecodeOffset = 1_234;
        const int PresentOffset = 3_456;
        const int ExtraClockTicks = 299;
        const int DualTimestampOverhead = 13;
        const int ContinuationWithNoAdaptationFlags = 340;
        const int FullContinuation = 341;
        const int ContinuationCapacity = 184;
        var timing = new MpegTsH264Timing(
            TimestampCycle + PresentOffset,
            TimestampCycle + DecodeOffset,
            ((TimestampCycle + 1) * ProgramClockReferenceRatio) + ExtraClockTicks);
        var (encoded, accessUnit) = Encode(size, timing, cancellationToken);
        var payload = ExtractPacketizedElementaryStream(encoded.Span[FirstPacketizedElementaryStreamOffset..]);
        var expectedLength = size <= ushort.MaxValue - DualTimestampOverhead ? size + DualTimestampOverhead : 0;

        await Assert.That((int)BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(sizeof(uint)))).IsEqualTo(expectedLength);
        await Assert.That(ReadTimestamp(payload.AsSpan(FixedPacketizedElementaryStreamHeaderSize))).IsEqualTo((long)PresentOffset);
        await Assert.That(ReadTimestamp(payload.AsSpan(FixedPacketizedElementaryStreamHeaderSize + TimestampSize))).IsEqualTo((long)DecodeOffset);
        await Assert.That(payload.AsSpan((FixedPacketizedElementaryStreamHeaderSize + TimestampSize + TimestampSize)..).SequenceEqual(accessUnit)).IsTrue();
        await Assert.That(ReadProgramClockReference(encoded.Span[FirstPacketizedElementaryStreamOffset..])).IsEqualTo((long)(ProgramClockReferenceRatio + ExtraClockTicks));
        if (size is ContinuationWithNoAdaptationFlags or FullContinuation)
        {
            await Assert.That(encoded.Span[(FirstPacketizedElementaryStreamOffset + PacketSize)..(FirstPacketizedElementaryStreamOffset + PacketSize + SectionOffset)].SequenceEqual(
                size == FullContinuation ? [0x47, 0x01, 0x00, 0x11, accessUnit[^ContinuationCapacity]] : [0x47, 0x01, 0x00, 0x31, 0x00])).IsTrue();
        }
    }

    /// <summary>Checks that validation and pre-cancellation do not poison a writer.</summary>
    /// <param name="cancellationToken">Cancels the successful writes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAccessUnit_RejectedTimingOrDelimiter_DoesNotAdvanceState(CancellationToken cancellationToken)
    {
        const int SmallAccessUnitSize = 11;
        const int FirstDecodingTimestamp = 9_000;
        const int SecondDecodingTimestamp = 18_000;
        const int ProgramClockReferenceLimit = 2_700_000;
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new MpegTsH264Writer(buffer);
        var first = new MpegTsH264Timing(FirstDecodingTimestamp, FirstDecodingTimestamp, 0);
        var accessUnit = CreateAccessUnit(SmallAccessUnitSize);
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, first, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(() => writer.WriteAccessUnit([], first, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => writer.WriteAccessUnit(new byte[SmallAccessUnitSize], first, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(buffer.WrittenCount).IsEqualTo(0);
        writer.WriteAccessUnit(accessUnit, first, cancellationToken);
        var expectedBytes = buffer.WrittenCount + PacketSize;
        var timing = new MpegTsH264Timing(SecondDecodingTimestamp, SecondDecodingTimestamp, ProgramClockReferenceLimit + 1);
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, timing, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, new(0, 0, 1), cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, new(0, SecondDecodingTimestamp, 1), cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, first, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        writer.WriteAccessUnit(accessUnit, new(SecondDecodingTimestamp, SecondDecodingTimestamp, 1), cancellationToken);
        await Assert.That(buffer.WrittenCount).IsEqualTo(expectedBytes);
    }

    /// <summary>Checks that a cancelled partial write cannot be followed by a discontinuous access unit.</summary>
    /// <param name="cancellationToken">Cancels the second write attempt.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAccessUnit_CancelledAfterOutput_CannotResume(CancellationToken cancellationToken)
    {
        const int SmallAccessUnitSize = 11;
        const int DecodingTime = 9_000;
        using var cancelWrite = new CancellationTokenSource();
        var buffer = new CancelAfterAdvanceBuffer(cancelWrite);
        var writer = new MpegTsH264Writer(buffer);
        var accessUnit = CreateAccessUnit(SmallAccessUnitSize);
        var timing = new MpegTsH264Timing(DecodingTime, DecodingTime, 0);

        await Assert.That(() => writer.WriteAccessUnit(accessUnit, timing, cancelWrite.Token)).Throws<OperationCanceledException>();
        await Assert.That(buffer.WrittenCount).IsEqualTo(FirstPacketizedElementaryStreamOffset);
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, timing, cancellationToken)).Throws<InvalidOperationException>();
        await Assert.That(buffer.WrittenCount).IsEqualTo(FirstPacketizedElementaryStreamOffset);
    }

    /// <summary>Checks repeating tables and independent continuity counters across rollover.</summary>
    /// <param name="cancellationToken">Cancels transport packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAccessUnit_ProgramClockReferenceAtRepetitionLimit_RepeatsTablesAndWrapsCounters(CancellationToken cancellationToken)
    {
        const int FrameCount = 17;
        const int DecodeTicksPerFrame = 9_000;
        const int SmallAccessUnitSize = 11;
        const int PacketsPerFrame = 3;
        const int ControlOffset = 3;
        const int ContinuityMask = 0x0F;
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new MpegTsH264Writer(buffer);
        var accessUnit = CreateAccessUnit(SmallAccessUnitSize);
        for (var index = 0; index < FrameCount; index++)
        {
            var decoding = (index + 1) * DecodeTicksPerFrame;
            writer.WriteAccessUnit(accessUnit, new(decoding, decoding, index * DecodeTicksPerFrame * ProgramClockReferenceRatio), cancellationToken);
        }

        await Assert.That(buffer.WrittenCount).IsEqualTo(FrameCount * PacketsPerFrame * PacketSize);
        for (var packetIndex = 0; packetIndex < FrameCount * PacketsPerFrame; packetIndex++)
        {
            var counter = buffer.WrittenSpan[(packetIndex * PacketSize) + ControlOffset] & ContinuityMask;
            await Assert.That(counter).IsEqualTo((packetIndex / PacketsPerFrame) & ContinuityMask);
        }
    }

    /// <summary>Fuzzes access-unit lengths and payload data while checking exact packetized elementary stream reconstruction.</summary>
    /// <param name="cancellationToken">Cancels transport packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAccessUnit_GeneratedPayloads_ReassemblesExactly(CancellationToken cancellationToken)
    {
        const int MinimumLength = 11;
        const int MaximumLength = 8_192;
        const int Iterations = 128;
        const string Seed = "0N0XIzNsQ0O2";
        const int Decode = 27_000;
        const int PresentationTimestampOnlySize = FixedPacketizedElementaryStreamHeaderSize + TimestampSize;
        var generator = Gen.Int[MinimumLength, MaximumLength].SelectMany(static length => Gen.Byte.Array[length]);
        await generator.SampleAsync(
            async accessUnit =>
            {
                SetDelimiter(accessUnit);
                var output = new ArrayBufferWriter<byte>();
                var writer = new MpegTsH264Writer(output);
                writer.WriteAccessUnit(accessUnit, new(Decode, Decode, 0), cancellationToken);
                var packetizedElementaryStream = ExtractPacketizedElementaryStream(output.WrittenSpan[FirstPacketizedElementaryStreamOffset..]);
                await Assert.That(packetizedElementaryStream.AsSpan(PresentationTimestampOnlySize).SequenceEqual(accessUnit)).IsTrue();
                await Assert.That(ReadTimestamp(packetizedElementaryStream.AsSpan(FixedPacketizedElementaryStreamHeaderSize))).IsEqualTo((long)Decode);
            },
            seed: Seed,
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Creates an authored buffer for testing the transport's opaque network abstraction layer payload.</summary>
    /// <param name="size">The full byte length.</param>
    /// <returns>The access-unit-shaped transport test input.</returns>
    private static byte[] CreateAccessUnit(int size)
    {
        var accessUnit = new byte[size];
        new SeededRandom(0x4D504547).NextBytes(accessUnit);
        SetDelimiter(accessUnit);
        return accessUnit;
    }

    /// <summary>Sets an Annex B access unit delimiter and the next network abstraction layer header.</summary>
    /// <param name="accessUnit">The generated opaque payload.</param>
    private static void SetDelimiter(Span<byte> accessUnit)
    {
        ReadOnlySpan<byte> delimiterAndNetworkAbstractionLayer = [0x00, 0x00, 0x00, 0x01, 0x09, 0x10, 0x00, 0x00, 0x01, 0x65];
        delimiterAndNetworkAbstractionLayer.CopyTo(accessUnit);
    }

    /// <summary>Reassembles one packetized elementary stream and checks transport framing and continuity independently.</summary>
    /// <param name="packets">The packets carrying only the specified packetized elementary stream.</param>
    /// <returns>The reconstructed packetized elementary stream bytes.</returns>
    /// <exception cref="InvalidDataException">A transport packet header is inconsistent.</exception>
    private static byte[] ExtractPacketizedElementaryStream(ReadOnlySpan<byte> packets)
    {
        const int HeaderSize = 4;
        const int ContinuityMask = 0x0F;
        const int HighPacketIdentifierAndStart = 1;
        const int LowPacketIdentifier = 2;
        const int ControlOffset = 3;
        const int FirstVideoPrefix = 0x41;
        const int VideoPrefix = 0x01;
        const int AdaptationAndPayload = 0x30;
        var bytes = new ArrayBufferWriter<byte>();
        var continuity = 0;
        var first = true;
        for (var offset = 0; offset < packets.Length; offset += PacketSize)
        {
            var packet = packets.Slice(offset, PacketSize);
            var control = packet[ControlOffset];
            if (packet[0] != 0x47 || packet[HighPacketIdentifierAndStart] != (first ? FirstVideoPrefix : VideoPrefix) || packet[LowPacketIdentifier] != 0 || (control & ContinuityMask) != continuity)
            {
                throw new InvalidDataException("Unexpected packetized elementary stream transport packet header.");
            }

            var start = (control & AdaptationAndPayload) == AdaptationAndPayload ? HeaderSize + 1 + packet[HeaderSize] : HeaderSize;
            bytes.Write(packet[start..]);
            continuity = (continuity + 1) & ContinuityMask;
            first = false;
        }

        return bytes.WrittenSpan.ToArray();
    }

    /// <summary>Checks the section including its stored cyclic redundancy check by shifting one input bit at a time.</summary>
    /// <param name="packet">The packet containing the complete section.</param>
    /// <returns>Whether the section has zero cyclic redundancy check residue.</returns>
    private static bool CheckSectionCyclicRedundancyCheck(ReadOnlySpan<byte> packet)
    {
        const int LengthFieldBytes = 3;
        const uint MostSignificantCyclicRedundancyCheckBit = 0x80000000;
        const uint Generator = 0x04C11DB7;
        const int ByteTopBit = 0x80;
        var section = packet[SectionOffset..];
        var length = BinaryPrimitives.ReadUInt16BigEndian(section[1..]) & SectionLengthMask;
        var state = uint.MaxValue;
        foreach (var value in section[..(length + LengthFieldBytes)])
        {
            for (var mask = ByteTopBit; mask != 0; mask >>= 1)
            {
                var feedback = ((value & mask) != 0) != ((state & MostSignificantCyclicRedundancyCheckBit) != 0);
                state <<= 1;
                if (feedback)
                {
                    state ^= Generator;
                }
            }
        }

        return state == 0;
    }

    /// <summary>Reads a 33-bit timestamp from its independently interpreted marker fields.</summary>
    /// <param name="bytes">The timestamp field.</param>
    /// <returns>The modulo 2³³ timestamp.</returns>
    private static long ReadTimestamp(ReadOnlySpan<byte> bytes)
    {
        const int TopBitsShift = 30;
        const int MiddleBitsShift = 15;
        const int TopBitsMask = 0x07;
        var high = (long)((bytes[0] >> 1) & TopBitsMask) << TopBitsShift;
        var middle = (long)(BinaryPrimitives.ReadUInt16BigEndian(bytes[1..]) >> 1) << MiddleBitsShift;
        var low = BinaryPrimitives.ReadUInt16BigEndian(bytes[(1 + sizeof(ushort))..]) >> 1;
        return high | middle | (uint)low;
    }

    /// <summary>Reads the clock base and extension from the first video packet.</summary>
    /// <param name="packet">The packet containing the adaptation field.</param>
    /// <returns>The modulo 2³³ program clock reference base plus extension, in 27 MHz ticks.</returns>
    private static long ReadProgramClockReference(ReadOnlySpan<byte> packet)
    {
        const int ProgramClockReferenceOffset = 6;
        const int BaseLowShift = 7;
        const int ByteBits = 8;
        var bytes = packet[ProgramClockReferenceOffset..];
        var whole = ((long)BinaryPrimitives.ReadUInt32BigEndian(bytes) << 1) | (uint)(bytes[sizeof(uint)] >> BaseLowShift);
        var extension = ((bytes[sizeof(uint)] & 1) << ByteBits) | bytes[sizeof(uint) + 1];
        return (whole * ProgramClockReferenceRatio) + extension;
    }

    /// <summary>Encodes a deterministic access unit and retains the source for comparison.</summary>
    /// <param name="size">The access unit's byte length.</param>
    /// <param name="timing">The unwrapped timestamps.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The transport stream bytes and the original payload.</returns>
    private static EncodedAccessUnit Encode(int size, MpegTsH264Timing timing, CancellationToken cancellationToken)
    {
        var accessUnit = CreateAccessUnit(size);
        var output = new ArrayBufferWriter<byte>();
        var writer = new MpegTsH264Writer(output);
        writer.WriteAccessUnit(accessUnit, timing, cancellationToken);
        return new(output.WrittenMemory, accessUnit);
    }

    /// <summary>A destination that requests cancellation as soon as any bytes are committed.</summary>
    /// <param name="cancelWrite">The token source supervising the write.</param>
    private sealed class CancelAfterAdvanceBuffer(CancellationTokenSource cancelWrite) : IBufferWriter<byte>
    {
        /// <summary>Gets the number of bytes committed to the backing buffer.</summary>
        internal int WrittenCount => Buffer.WrittenCount;

        /// <summary>Gets the underlying transport buffer.</summary>
        private ArrayBufferWriter<byte> Buffer { get; } = new();

        /// <inheritdoc/>
        void IBufferWriter<byte>.Advance(int count)
        {
            Buffer.Advance(count);
            cancelWrite.Cancel();
        }

        /// <inheritdoc/>
        Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => Buffer.GetMemory(sizeHint);

        /// <inheritdoc/>
        Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => Buffer.GetSpan(sizeHint);
    }

    /// <summary>The encoded result and original access-unit bytes.</summary>
    /// <param name="Transport">The written transport packets.</param>
    /// <param name="Source">The original Annex B bytes.</param>
    private sealed record EncodedAccessUnit(ReadOnlyMemory<byte> Transport, byte[] Source);
}
