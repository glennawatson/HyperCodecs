// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using HyperCodecs.Checksums;

namespace HyperCodecs.Flac;

/// <summary>Writes native FLAC STREAMINFO and fixed-block headers from RFC 9639 §§8.2 and 9.1.</summary>
internal static class FlacWriteHeaders
{
    /// <summary>The native signature and the STREAMINFO header length combined.</summary>
    private const int PrefixBytes = sizeof(ulong);

    /// <summary>The highest header size selection threshold for a one-byte block length.</summary>
    private const int ShortBlockLimit = byte.MaxValue + 1;

    /// <summary>The fixed-block sync word with its strategy bit.</summary>
    private const ushort FixedSynchronisation = 0xFFF8;

    /// <summary>The block code for an explicit one-byte size minus one.</summary>
    private const int ShortSizeCode = 6;

    /// <summary>The block code for an explicit two-byte size minus one.</summary>
    private const int LongSizeCode = 7;

    /// <summary>The code for a sample rate written in kHz.</summary>
    private const int RateKilohertz = 12;

    /// <summary>The code for a sample rate written directly in Hz.</summary>
    private const int RateHertz = 13;

    /// <summary>The code for a sample rate written in units of ten Hz.</summary>
    private const int RateTensOfHertz = 14;

    /// <summary>The beginning of the sample rate and channel header codes.</summary>
    private const int HeaderCodesOffset = sizeof(ushort);

    /// <summary>The leading number marker and the shift between its payload groups.</summary>
    private const uint ContinuationMark = 0x80;

    /// <summary>The mask of a continuation byte's payload.</summary>
    private const uint ContinuationMask = 0x3F;

    /// <summary>The bits of payload in a number continuation byte.</summary>
    private const int ContinuationBits = 6;

    /// <summary>The capacity added by one continuation byte after the prefix loses a bit.</summary>
    private const int NetBitsPerByte = ContinuationBits - 1;

    /// <summary>The number of bits in a header nibble.</summary>
    private const int NibbleBits = 4;

    /// <summary>Writes the required metadata block with the known sample count and unspecified frame bounds and MD5.</summary>
    /// <param name="destination">The native file writer.</param>
    /// <param name="format">The declared PCM layout.</param>
    /// <param name="total">The number of samples per channel.</param>
    internal static void WriteStreamInformation(IBufferWriter<byte> destination, FlacEncodingFormat format, int total)
    {
        const int Length = PrefixBytes + FlacStreamInformation.Length;
        var prefix = destination.GetSpan(Length)[..Length];
        prefix.Clear();
        "fLaC"u8.CopyTo(prefix);
        const uint LastBlock = 0x8000_0000;
        BinaryPrimitives.WriteUInt32BigEndian(prefix[sizeof(uint)..], LastBlock | FlacStreamInformation.Length);
        var streamInformation = prefix[PrefixBytes..];
        BinaryPrimitives.WriteUInt16BigEndian(streamInformation, (ushort)format.BlockSize);
        BinaryPrimitives.WriteUInt16BigEndian(streamInformation[sizeof(ushort)..], (ushort)format.BlockSize);
        const int LayoutOffset = 10;
        const int TotalBits = 36;
        const int DepthBits = 5;
        const int ChannelBits = 3;
        var layout = ((ulong)format.SampleRate << (TotalBits + DepthBits + ChannelBits))
            | ((ulong)(format.Channels - 1) << (TotalBits + DepthBits))
            | ((ulong)(format.BitsPerSample - 1) << TotalBits)
            | (uint)total;
        BinaryPrimitives.WriteUInt64BigEndian(streamInformation[LayoutOffset..], layout);
        destination.Advance(Length);
    }

    /// <summary>Writes the frame number, explicit dimensions when needed, and the header CRC.</summary>
    /// <param name="destination">Space for the largest frame header.</param>
    /// <param name="format">The stream's PCM layout.</param>
    /// <param name="size">The number of samples per channel in this frame.</param>
    /// <param name="assignment">The FLAC independent or stereo assignment.</param>
    /// <param name="number">The zero-based fixed-block frame number.</param>
    /// <returns>The header length including the CRC.</returns>
    internal static int WriteFrameHeader(Span<byte> destination, FlacEncodingFormat format, int size, int assignment, uint number)
    {
        var rateCode = GetRateCode(format.SampleRate);
        var sizeCode = GetBlockSizeCode(size);
        BinaryPrimitives.WriteUInt16BigEndian(destination, FixedSynchronisation);
        destination[HeaderCodesOffset] = (byte)((sizeCode << NibbleBits) | rateCode);
        var depth = FlacFrameHeader.GetSampleSizeCode(format.BitsPerSample);
        destination[HeaderCodesOffset + 1] = (byte)((assignment << NibbleBits) | (depth << 1));
        var position = sizeof(uint) + WriteNumber(destination[sizeof(uint)..], number);
        position += WriteBlockSize(destination[position..], sizeCode, size);
        position += WriteRate(destination[position..], rateCode, format.SampleRate);
        destination[position] = CyclicRedundancyCheck8.Compute(destination[..position]);
        return position + 1;
    }

    /// <summary>Writes a number using the FLAC coded-number prefixes, not a text encoding.</summary>
    /// <param name="destination">Space for the largest coded number.</param>
    /// <param name="number">The unsigned frame index, limited to 31 bits by the format.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int WriteNumber(Span<byte> destination, uint number)
    {
        if (number < ContinuationMark)
        {
            destination[0] = (byte)number;
            return 1;
        }

        var count = (BitOperations.Log2(number) + NetBitsPerByte - 1) / NetBitsPerByte;
        for (var index = count - 1; index > 0; index--)
        {
            destination[index] = (byte)(ContinuationMark | (number & ContinuationMask));
            number >>= ContinuationBits;
        }

        const uint Prefix = 0xFF00;
        destination[0] = (byte)((Prefix >> count) | number);
        return count;
    }

    /// <summary>Finds the predefined block code or the smallest explicit field.</summary>
    /// <param name="size">The positive block size.</param>
    /// <returns>The frame's block size code.</returns>
    private static int GetBlockSizeCode(int size)
    {
        if (size >= ShortBlockLimit && BitOperations.IsPow2(size))
        {
            return BitOperations.Log2((uint)size);
        }

        return size <= ShortBlockLimit ? ShortSizeCode : LongSizeCode;
    }

    /// <summary>Chooses an explicit frame rate when it can be represented.</summary>
    /// <param name="rate">The stream's sample rate in Hz.</param>
    /// <returns>The frame rate code, or zero to use STREAMINFO.</returns>
    private static int GetRateCode(int rate)
    {
        var fixedCode = FlacFrameHeader.GetFixedRateCode(rate);
        if (fixedCode >= 0)
        {
            return fixedCode;
        }

        const int Thousand = 1_000;
        const int Ten = 10;
        if (rate <= ushort.MaxValue)
        {
            return RateHertz;
        }

        if (rate <= byte.MaxValue * Thousand && rate % Thousand == 0)
        {
            return RateKilohertz;
        }

        return rate <= ushort.MaxValue * Ten && rate % Ten == 0 ? RateTensOfHertz : 0;
    }

    /// <summary>Writes the block length only for the explicit codes.</summary>
    /// <param name="destination">Space for the size field.</param>
    /// <param name="code">The block size code.</param>
    /// <param name="size">The number of samples in the block.</param>
    /// <returns>The bytes written.</returns>
    private static int WriteBlockSize(Span<byte> destination, int code, int size)
    {
        switch (code)
        {
            case ShortSizeCode:
            {
                destination[0] = (byte)(size - 1);
                return sizeof(byte);
            }

            case LongSizeCode:
            {
                BinaryPrimitives.WriteUInt16BigEndian(destination, (ushort)(size - 1));
                return sizeof(ushort);
            }

            default:
            {
                return 0;
            }
        }
    }

    /// <summary>Writes the rate field for an explicitly signalled uncommon rate.</summary>
    /// <param name="destination">Space for the extended field.</param>
    /// <param name="code">The rate code.</param>
    /// <param name="rate">The sample rate in hertz.</param>
    /// <returns>The bytes written.</returns>
    private static int WriteRate(Span<byte> destination, int code, int rate)
    {
        const int Thousand = 1_000;
        const int Ten = 10;
        switch (code)
        {
            case RateKilohertz:
            {
                destination[0] = (byte)(rate / Thousand);
                return sizeof(byte);
            }

            case RateHertz or RateTensOfHertz:
            {
                BinaryPrimitives.WriteUInt16BigEndian(destination, (ushort)(code == RateHertz ? rate : rate / Ten));
                return sizeof(ushort);
            }

            default:
            {
                return 0;
            }
        }
    }
}
