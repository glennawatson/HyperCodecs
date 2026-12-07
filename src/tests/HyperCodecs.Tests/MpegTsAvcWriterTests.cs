// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Tests;

/// <summary>Checks H.222.0 packet framing and lossless carriage of Annex B bytes.</summary>
public sealed class MpegTsAvcWriterTests
{
    /// <summary>The number of bytes in a transport packet.</summary>
    private const int PacketSize = 188;

    /// <summary>The first output packet containing PES bytes.</summary>
    private const int FirstPesOffset = PacketSize + PacketSize;

    /// <summary>The packet prefix preceding section bytes.</summary>
    private const int SectionOffset = 5;

    /// <summary>The mask for the 12-bit section length.</summary>
    private const int SectionLengthMask = 0x0FFF;

    /// <summary>The clock rate ratio between PCR and PTS.</summary>
    private const int PcrRatio = 300;

    /// <summary>The PES bytes before the optional timestamp fields.</summary>
    private const int FixedPesHeaderSize = 9;

    /// <summary>The number of bytes in one timestamp field.</summary>
    private const int TimestampSize = 5;

    /// <summary>The modulus for PCR base, PTS and DTS.</summary>
    private const long TimestampCycle = 1L << 33;

    /// <summary>Checks exact PAT, PMT, CRC residues, PCR and the aligned PES header.</summary>
    /// <param name="cancellationToken">Cancels transport packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAccessUnit_ShortInput_WritesExactTablesAndPes(CancellationToken cancellationToken)
    {
        const int SmallAccessUnitSize = 11;
        const int ProgramPacketCount = 3;
        const int PcrFixedEnd = 12;
        const int PayloadOffset = 163;
        const int Pts = 90_000;
        const int Pcr = 150;
        const string Association = "474000100000B00D0001C100000001F000";
        const string Map = "475000100002B0160001C10000E100F0001BE100F0042A027E1F";
        const string Video = "474100309E10000000007E96";
        const string Pes = "000001E00013848005210005BF21";
        var accessUnit = CreateAccessUnit(SmallAccessUnitSize);
        var output = new ArrayBufferWriter<byte>();
        var writer = new MpegTsAvcWriter(output);
        writer.WriteAccessUnit(accessUnit, new(Pts, Pts, Pcr), cancellationToken);

        var packets = output.WrittenMemory;
        await Assert.That(packets.Length).IsEqualTo(ProgramPacketCount * PacketSize);
        await Assert.That(Convert.ToHexString(packets.Span[..(Association.Length / sizeof(ushort))])).IsEqualTo(Association);
        await Assert.That(Convert.ToHexString(packets.Span.Slice(PacketSize, Map.Length / sizeof(ushort)))).IsEqualTo(Map);
        await Assert.That(CheckSectionCrc(packets.Span[..PacketSize])).IsTrue();
        await Assert.That(CheckSectionCrc(packets.Span.Slice(PacketSize, PacketSize))).IsTrue();
        await Assert.That(Convert.ToHexString(packets.Span.Slice(FirstPesOffset, PcrFixedEnd))).IsEqualTo(Video);
        await Assert.That(packets.Span[(FirstPesOffset + PcrFixedEnd)..(FirstPesOffset + PayloadOffset)].IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
        await Assert.That(Convert.ToHexString(packets.Span.Slice(FirstPesOffset + PayloadOffset, Pes.Length / sizeof(ushort)))).IsEqualTo(Pes);
        await Assert.That(packets.Span[^SmallAccessUnitSize..].SequenceEqual(accessUnit)).IsTrue();
    }

    /// <summary>Verifies all stuffing boundary cases and a PES larger than its 16-bit length field.</summary>
    /// <param name="size">The access-unit byte length.</param>
    /// <param name="cancellationToken">Cancels transport packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(157)] // Fills the first packet with both timestamps and PCR.
    [Arguments(158)] // One byte in the continuation.
    [Arguments(340)] // Leaves a zero-length adaptation field.
    [Arguments(341)] // Fills the continuation without an adaptation field.
    [Arguments(65_522)] // Maximum explicitly signalled PES length with both timestamps.
    [Arguments(65_523)] // First PES that needs an unbounded length.
    public async Task WriteAccessUnit_WrappedClockAndSplitPayload_PreservesEveryByte(int size, CancellationToken cancellationToken)
    {
        const int DecodeOffset = 1_234;
        const int PresentOffset = 3_456;
        const int ExtraClockTicks = 299;
        const int DualTimestampOverhead = 13;
        const int ContinuationWithNoAdaptationFlags = 340;
        const int FullContinuation = 341;
        const int ContinuationCapacity = 184;
        var (encoded, accessUnit) = Encode(size, new(TimestampCycle + PresentOffset, TimestampCycle + DecodeOffset, ((TimestampCycle + 1) * PcrRatio) + ExtraClockTicks), cancellationToken);
        var payload = ExtractPes(encoded.Span[FirstPesOffset..]);
        var expectedLength = size <= ushort.MaxValue - DualTimestampOverhead ? size + DualTimestampOverhead : 0;

        await Assert.That((int)BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(sizeof(uint)))).IsEqualTo(expectedLength);
        await Assert.That(ReadTimestamp(payload.AsSpan(FixedPesHeaderSize))).IsEqualTo((long)PresentOffset);
        await Assert.That(ReadTimestamp(payload.AsSpan(FixedPesHeaderSize + TimestampSize))).IsEqualTo((long)DecodeOffset);
        await Assert.That(payload.AsSpan((FixedPesHeaderSize + TimestampSize + TimestampSize)..).SequenceEqual(accessUnit)).IsTrue();
        await Assert.That(ReadPcr(encoded.Span[FirstPesOffset..])).IsEqualTo((long)(PcrRatio + ExtraClockTicks));
        if (size is ContinuationWithNoAdaptationFlags or FullContinuation)
        {
            await Assert.That(encoded.Span[(FirstPesOffset + PacketSize)..(FirstPesOffset + PacketSize + SectionOffset)].SequenceEqual(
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
        const int FirstDts = 9_000;
        const int SecondDts = 18_000;
        const int PcrLimit = 2_700_000;
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new MpegTsAvcWriter(buffer);
        var first = new MpegTsAvcTiming(FirstDts, FirstDts, 0);
        var accessUnit = CreateAccessUnit(SmallAccessUnitSize);
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, first, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(() => writer.WriteAccessUnit([], first, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => writer.WriteAccessUnit(new byte[SmallAccessUnitSize], first, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(buffer.WrittenCount).IsEqualTo(0);
        writer.WriteAccessUnit(accessUnit, first, cancellationToken);
        var expectedBytes = buffer.WrittenCount + PacketSize;
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, new(SecondDts, SecondDts, PcrLimit + 1), cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, new(0, 0, 1), cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, new(0, SecondDts, 1), cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, first, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        writer.WriteAccessUnit(accessUnit, new(SecondDts, SecondDts, 1), cancellationToken);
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
        var writer = new MpegTsAvcWriter(buffer);
        var accessUnit = CreateAccessUnit(SmallAccessUnitSize);
        var timing = new MpegTsAvcTiming(DecodingTime, DecodingTime, 0);

        await Assert.That(() => writer.WriteAccessUnit(accessUnit, timing, cancelWrite.Token)).Throws<OperationCanceledException>();
        await Assert.That(buffer.WrittenCount).IsEqualTo(FirstPesOffset);
        await Assert.That(() => writer.WriteAccessUnit(accessUnit, timing, cancellationToken)).Throws<InvalidOperationException>();
        await Assert.That(buffer.WrittenCount).IsEqualTo(FirstPesOffset);
    }

    /// <summary>Checks repeating tables and independent continuity counters across rollover.</summary>
    /// <param name="cancellationToken">Cancels transport packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAccessUnit_PcrAtRepetitionLimit_RepeatsTablesAndWrapsCounters(CancellationToken cancellationToken)
    {
        const int FrameCount = 17;
        const int DecodeTicksPerFrame = 9_000;
        const int SmallAccessUnitSize = 11;
        const int PacketsPerFrame = 3;
        const int ControlOffset = 3;
        const int ContinuityMask = 0x0F;
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new MpegTsAvcWriter(buffer);
        var accessUnit = CreateAccessUnit(SmallAccessUnitSize);
        for (var index = 0; index < FrameCount; index++)
        {
            var decoding = (index + 1) * DecodeTicksPerFrame;
            writer.WriteAccessUnit(accessUnit, new(decoding, decoding, index * DecodeTicksPerFrame * PcrRatio), cancellationToken);
        }

        await Assert.That(buffer.WrittenCount).IsEqualTo(FrameCount * PacketsPerFrame * PacketSize);
        for (var packetIndex = 0; packetIndex < FrameCount * PacketsPerFrame; packetIndex++)
        {
            var counter = buffer.WrittenSpan[(packetIndex * PacketSize) + ControlOffset] & ContinuityMask;
            await Assert.That(counter).IsEqualTo((packetIndex / PacketsPerFrame) & ContinuityMask);
        }
    }

    /// <summary>Fuzzes access-unit lengths and payload data while checking exact PES reconstruction.</summary>
    /// <param name="cancellationToken">Cancels transport packet writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAccessUnit_GeneratedPayloads_ReassemblesExactly(CancellationToken cancellationToken)
    {
        const int MinLength = 11;
        const int MaxLength = 8_192;
        const int Iterations = 128;
        const string Seed = "0N0XIzNsQ0O2";
        const int Decode = 27_000;
        const int PtsOnlySize = FixedPesHeaderSize + TimestampSize;
        var generator = Gen.Int[MinLength, MaxLength].SelectMany(static length => Gen.Byte.Array[length]);
        await generator.SampleAsync(
            async accessUnit =>
            {
                SetDelimiter(accessUnit);
                var output = new ArrayBufferWriter<byte>();
                var writer = new MpegTsAvcWriter(output);
                writer.WriteAccessUnit(accessUnit, new(Decode, Decode, 0), cancellationToken);
                var pes = ExtractPes(output.WrittenSpan[FirstPesOffset..]);
                await Assert.That(pes.AsSpan(PtsOnlySize).SequenceEqual(accessUnit)).IsTrue();
                await Assert.That(ReadTimestamp(pes.AsSpan(FixedPesHeaderSize))).IsEqualTo((long)Decode);
            },
            seed: Seed,
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Creates an authored buffer for testing the transport's opaque NAL payload.</summary>
    /// <param name="size">The full byte length.</param>
    /// <returns>The access-unit-shaped transport test input.</returns>
    private static byte[] CreateAccessUnit(int size)
    {
        var accessUnit = new byte[size];
        new SeededRandom(0x4D504547).NextBytes(accessUnit);
        SetDelimiter(accessUnit);
        return accessUnit;
    }

    /// <summary>Sets an Annex B access unit delimiter and the next NAL header.</summary>
    /// <param name="accessUnit">The generated opaque payload.</param>
    private static void SetDelimiter(Span<byte> accessUnit)
    {
        ReadOnlySpan<byte> delimiterAndNal = [0x00, 0x00, 0x00, 0x01, 0x09, 0x10, 0x00, 0x00, 0x01, 0x65];
        delimiterAndNal.CopyTo(accessUnit);
    }

    /// <summary>Reassembles one PES and checks transport framing and continuity independently.</summary>
    /// <param name="packets">The packets carrying only the specified PES.</param>
    /// <returns>The reconstructed PES bytes.</returns>
    /// <exception cref="InvalidDataException">A transport packet header is inconsistent.</exception>
    private static byte[] ExtractPes(ReadOnlySpan<byte> packets)
    {
        const int HeaderSize = 4;
        const int ContinuityMask = 0x0F;
        const int HighPidAndStart = 1;
        const int LowPid = 2;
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
            if (packet[0] != 0x47 || packet[HighPidAndStart] != (first ? FirstVideoPrefix : VideoPrefix) || packet[LowPid] != 0 || (control & ContinuityMask) != continuity)
            {
                throw new InvalidDataException("Unexpected PES transport packet header.");
            }

            var start = (control & AdaptationAndPayload) == AdaptationAndPayload ? HeaderSize + 1 + packet[HeaderSize] : HeaderSize;
            bytes.Write(packet[start..]);
            continuity = (continuity + 1) & ContinuityMask;
            first = false;
        }

        return bytes.WrittenSpan.ToArray();
    }

    /// <summary>Checks the section including its stored CRC by shifting one input bit at a time.</summary>
    /// <param name="packet">The packet containing the complete section.</param>
    /// <returns>Whether the section has zero CRC residue.</returns>
    private static bool CheckSectionCrc(ReadOnlySpan<byte> packet)
    {
        const int LengthFieldBytes = 3;
        const uint MostSignificantCrcBit = 0x80000000;
        const uint Generator = 0x04C11DB7;
        const int ByteTopBit = 0x80;
        var section = packet[SectionOffset..];
        var length = BinaryPrimitives.ReadUInt16BigEndian(section[1..]) & SectionLengthMask;
        var state = uint.MaxValue;
        foreach (var value in section[..(length + LengthFieldBytes)])
        {
            for (var mask = ByteTopBit; mask != 0; mask >>= 1)
            {
                var feedback = ((value & mask) != 0) != ((state & MostSignificantCrcBit) != 0);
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
    /// <returns>The modulo 2³³ PCR base plus extension, in 27 MHz ticks.</returns>
    private static long ReadPcr(ReadOnlySpan<byte> packet)
    {
        const int PcrOffset = 6;
        const int BaseLowShift = 7;
        const int ByteBits = 8;
        var bytes = packet[PcrOffset..];
        var whole = ((long)BinaryPrimitives.ReadUInt32BigEndian(bytes) << 1) | (uint)(bytes[sizeof(uint)] >> BaseLowShift);
        var extension = ((bytes[sizeof(uint)] & 1) << ByteBits) | bytes[sizeof(uint) + 1];
        return (whole * PcrRatio) + extension;
    }

    /// <summary>Encodes a deterministic access unit and retains the source for comparison.</summary>
    /// <param name="size">The access unit's byte length.</param>
    /// <param name="timing">The unwrapped timestamps.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The transport stream bytes and the original payload.</returns>
    private static EncodedAccessUnit Encode(int size, MpegTsAvcTiming timing, CancellationToken cancellationToken)
    {
        var accessUnit = CreateAccessUnit(size);
        var output = new ArrayBufferWriter<byte>();
        var writer = new MpegTsAvcWriter(output);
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
