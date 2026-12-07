// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Calculates the unreflected, uncomplemented IEEE remainder from RFC 9043 section 4.9.3.</summary>
internal static class Ffv1Parity
{
    /// <summary>The IEEE generator without its implicit leading coefficient.</summary>
    private const uint Polynomial = 0x04C11DB7;

    /// <summary>The high coefficient of the 32-bit CRC state.</summary>
    private const uint HighBit = 0x80000000;

    /// <summary>The offset of the first processed bit within the CRC word.</summary>
    private const int HighByteShift = 24;

    /// <summary>The number of bit positions processed by each table lookup.</summary>
    private const int ByteBits = 8;

    /// <summary>The shift of the second byte in a big-endian word.</summary>
    private const int SecondShift = 16;

    /// <summary>The number of possible byte values and the stride between tables.</summary>
    private const int ByteValues = 256;

    /// <summary>The table for the second-to-last byte in a word.</summary>
    private const int Row1 = ByteValues;

    /// <summary>The table for the second byte in a word.</summary>
    private const int Row2 = Row1 + ByteValues;

    /// <summary>The table for the first byte in a word.</summary>
    private const int Row3 = Row2 + ByteValues;

    /// <summary>The contribution of each byte according to its position within a word.</summary>
    private static readonly uint[] Tables = Build();

    /// <summary>Appends bytes to the running remainder without changing bit or byte order.</summary>
    /// <param name="data">The next contiguous byte run.</param>
    /// <param name="previous">The preceding remainder, or zero for a new protected block.</param>
    /// <returns>The remainder including the supplied bytes.</returns>
    internal static uint Append(ReadOnlySpan<byte> data, uint previous)
    {
        var tables = Tables;
        while (data.Length >= sizeof(uint))
        {
            var combined = previous ^ BinaryPrimitives.ReadUInt32BigEndian(data);
            previous = tables[Row3 + (combined >> HighByteShift)] ^ tables[Row2 + (byte)(combined >> SecondShift)]
                ^ tables[Row1 + (byte)(combined >> ByteBits)] ^ tables[(byte)combined];
            data = data[sizeof(uint)..];
        }

        foreach (var value in data)
        {
            previous = (previous << ByteBits) ^ tables[(byte)((previous >> HighByteShift) ^ value)];
        }

        return previous;
    }

    /// <summary>Precomputes the remainder for each byte at each of the four word positions.</summary>
    /// <returns>The byte-position tables.</returns>
    private static uint[] Build()
    {
        var table = new uint[Row3 + ByteValues];
        for (var value = 0; value < ByteValues; value++)
        {
            var remainder = (uint)value << HighByteShift;
            for (var bit = 0; bit < ByteBits; bit++)
            {
                remainder = (remainder << 1) ^ ((remainder & HighBit) == 0 ? 0 : Polynomial);
            }

            table[value] = remainder;
        }

        for (var index = ByteValues; index < table.Length; index++)
        {
            var previous = table[index - ByteValues];
            table[index] = (previous << ByteBits) ^ table[previous >> HighByteShift];
        }

        return table;
    }
}
