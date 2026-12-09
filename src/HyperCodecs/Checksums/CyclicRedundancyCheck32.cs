// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Checksums;

/// <summary>Computes the reflected IEEE CRC-32 used in PNG chunks.</summary>
internal static class CyclicRedundancyCheck32
{
    /// <summary>The reflected generator polynomial.</summary>
    private const uint Polynomial = 0xEDB88320U;

    /// <summary>The position of each byte in a 32-bit word.</summary>
    private const int SecondShift = 8;

    /// <summary>The position of the third byte in a word.</summary>
    private const int ThirdShift = 16;

    /// <summary>The position of the fourth byte in a word.</summary>
    private const int FourthShift = 24;

    /// <summary>The number of possible byte values.</summary>
    private const int ByteValues = 256;

    /// <summary>The offsets of the additional slicing tables.</summary>
    private const int Row1 = ByteValues;

    /// <summary>The offset of the third slicing table.</summary>
    private const int Row2 = Row1 + ByteValues;

    /// <summary>The offset of the fourth slicing table.</summary>
    private const int Row3 = Row2 + ByteValues;

    /// <summary>The maximum CRC block size between cancellation checks.</summary>
    private const int CancellationInterval = 64 * 1024;

    /// <summary>The minimum size at which to fold complete vectors before the scalar remainder.</summary>
    private const int FoldThreshold = 128;

    /// <summary>The reflected remainder of x^192 modulo the IEEE polynomial, shifted to bit 32.</summary>
    private const ulong FoldUpper = 0x32B39DA300000000UL;

    /// <summary>The reflected remainder of x^128 modulo the IEEE polynomial, shifted to bit 32.</summary>
    private const ulong FoldLower = 0xA06A251700000000UL;

    /// <summary>The contribution of each byte at each offset.</summary>
    private static readonly uint[] Tables = BuildTables();

    /// <summary>Computes the checksum of the supplied bytes.</summary>
    /// <param name="data">The input bytes.</param>
    /// <param name="cancellationToken">Cancels long checksum calculations.</param>
    /// <returns>The IEEE CRC-32.</returns>
    internal static uint Compute(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cyclicRedundancyCheck = uint.MaxValue;
        while (data.Length > CancellationInterval)
        {
            cyclicRedundancyCheck = Append(data[..CancellationInterval], cyclicRedundancyCheck);
            data = data[CancellationInterval..];
            cancellationToken.ThrowIfCancellationRequested();
        }

        return ~Append(data, cyclicRedundancyCheck);
    }

    /// <summary>Processes bytes without finalising the checksum.</summary>
    /// <param name="data">The next bytes.</param>
    /// <param name="cyclicRedundancyCheck">The current checksum.</param>
    /// <returns>The intermediate checksum for the next block.</returns>
    private static uint Append(ReadOnlySpan<byte> data, uint cyclicRedundancyCheck) => Pclmulqdq.IsSupported && data.Length >= FoldThreshold
        ? AppendFolded(data, cyclicRedundancyCheck)
        : AppendScalar(data, cyclicRedundancyCheck);

    /// <summary>Folds all complete vectors to one block congruent modulo the IEEE polynomial.</summary>
    /// <param name="data">A block long enough to contain multiple full vectors.</param>
    /// <param name="cyclicRedundancyCheck">The reflected checksum entering the block.</param>
    /// <returns>The checksum after the folded block and its partial tail.</returns>
    private static uint AppendFolded(ReadOnlySpan<byte> data, uint cyclicRedundancyCheck)
    {
        const int VectorBytes = 16;
        const byte BothUpper = 0x11;
        const byte LaneHighBit = 63;
        var factors = Vector128.Create(FoldUpper, FoldLower);
        ref var input = ref MemoryMarshal.GetReference(data);
        var folded = Vector128.LoadUnsafe(ref input).AsUInt64() ^ Vector128.CreateScalar((ulong)cyclicRedundancyCheck);
        var index = Vector128<byte>.Count;
        for (; index <= data.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var product = Pclmulqdq.CarrylessMultiply(folded, factors, 0) ^ Pclmulqdq.CarrylessMultiply(folded, factors, BothUpper);

            // The earliest file bit represents the highest degree. Restoring that reflected alignment also carries across the lanes.
            var carry = Sse2.ShiftLeftLogical128BitLane(product >>> LaneHighBit, sizeof(ulong));
            folded = (product << 1) ^ carry ^ Vector128.LoadUnsafe(ref input, (nuint)index).AsUInt64();
        }

        Span<byte> remainder = stackalloc byte[VectorBytes];
        folded.AsByte().StoreUnsafe(ref MemoryMarshal.GetReference(remainder));
        return AppendScalar(data[index..], AppendScalar(remainder, 0));
    }

    /// <summary>Processes four bytes at a time followed by the scalar tail.</summary>
    /// <param name="data">The bytes to append.</param>
    /// <param name="cyclicRedundancyCheck">The reflected checksum entering the block.</param>
    /// <returns>The checksum without final inversion.</returns>
    private static uint AppendScalar(ReadOnlySpan<byte> data, uint cyclicRedundancyCheck)
    {
        while (data.Length >= sizeof(uint))
        {
            var word = cyclicRedundancyCheck ^ BinaryPrimitives.ReadUInt32LittleEndian(data);
            cyclicRedundancyCheck = Tables[Row3 + (byte)word] ^ Tables[Row2 + (byte)(word >> SecondShift)]
                ^ Tables[Row1 + (byte)(word >> ThirdShift)] ^ Tables[word >> FourthShift];
            data = data[sizeof(uint)..];
        }

        foreach (var value in data)
        {
            cyclicRedundancyCheck = Tables[(byte)(cyclicRedundancyCheck ^ value)] ^ (cyclicRedundancyCheck >> SecondShift);
        }

        return cyclicRedundancyCheck;
    }

    /// <summary>Builds the four byte-position tables.</summary>
    /// <returns>The tables in byte order.</returns>
    private static uint[] BuildTables()
    {
        var tables = new uint[Row3 + ByteValues];
        for (var value = 0; value < ByteValues; value++)
        {
            var cyclicRedundancyCheck = (uint)value;
            for (var bit = 0; bit < SecondShift; bit++)
            {
                cyclicRedundancyCheck = (cyclicRedundancyCheck >> 1) ^ ((cyclicRedundancyCheck & 1) == 0 ? 0 : Polynomial);
            }

            tables[value] = cyclicRedundancyCheck;
        }

        for (var index = ByteValues; index < tables.Length; index++)
        {
            var previous = tables[index - ByteValues];
            tables[index] = TablesForByte(tables, previous);
        }

        return tables;
    }

    /// <summary>Shifts a checksum by one zero byte.</summary>
    /// <param name="tables">The table of single byte contributions.</param>
    /// <param name="cyclicRedundancyCheck">The previous checksum.</param>
    /// <returns>The shifted checksum.</returns>
    private static uint TablesForByte(uint[] tables, uint cyclicRedundancyCheck) => tables[(byte)cyclicRedundancyCheck] ^ (cyclicRedundancyCheck >> SecondShift);
}
