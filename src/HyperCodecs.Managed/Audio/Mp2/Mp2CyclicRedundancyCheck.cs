// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Mp3;

namespace HyperCodecs.Mp2;

/// <summary>
/// The check of a protected layer 1 or 2 frame: a 16 bit cyclic redundancy check with the polynomial x^16 + x^15 + x^2 + 1, starting at
/// all ones, over the last two bytes of the header and the bit allocation (and scale factor selection) bits that follow the check.
/// </summary>
internal static class Mp2CyclicRedundancyCheck
{
    /// <summary>The polynomial without its top bit.</summary>
    private const ushort Polynomial = 0x8005;

    /// <summary>The value the register starts with.</summary>
    private const ushort Seed = 0xFFFF;

    /// <summary>The top bit of the register.</summary>
    private const int TopBit = 0x8000;

    /// <summary>The shift that brings the top bit of the register down to bit 0.</summary>
    private const int TopBitShift = 15;

    /// <summary>The values a byte holds.</summary>
    private const int ByteValues = 256;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The shift that divides a bit count by the bits in a byte.</summary>
    private const int ByteShift = 3;

    /// <summary>The index of the third header byte, where the protected part of the header starts.</summary>
    private const int ProtectedHeaderStart = 2;

    /// <summary>The table of the register after each byte value.</summary>
    private static readonly ReadOnlyMemory<ushort> Table = BuildTable();

    /// <summary>Checks the stored value against the protected bits of a frame.</summary>
    /// <param name="frame">The whole frame: the header, the check and the data.</param>
    /// <param name="protectedBits">The bits of the data, from the byte after the check, that the check covers.</param>
    /// <returns>Whether the check matches.</returns>
    internal static bool Matches(ReadOnlySpan<byte> frame, long protectedBits)
    {
        var dataStart = Mp3FrameHeader.Length + Mp3FrameHeader.CyclicRedundancyCheckLength;
        var data = frame[dataStart..];
        if (((protectedBits + ByteBits - 1) >> ByteShift) > data.Length)
        {
            return false;
        }

        var table = Table.Span;
        var register = Seed;
        register = Next(table, register, frame[ProtectedHeaderStart]);
        register = Next(table, register, frame[ProtectedHeaderStart + 1]);
        var wholeBytes = (int)(protectedBits >> ByteShift);
        foreach (var value in data[..wholeBytes])
        {
            register = Next(table, register, value);
        }

        var tailBits = (int)(protectedBits & (ByteBits - 1));
        if (tailBits != 0)
        {
            register = Tail(register, data[wholeBytes], tailBits);
        }

        return register == BinaryPrimitives.ReadUInt16BigEndian(frame[Mp3FrameHeader.Length..]);
    }

    /// <summary>Feeds one byte to the register.</summary>
    /// <param name="table">The table.</param>
    /// <param name="register">The register.</param>
    /// <param name="value">The byte.</param>
    /// <returns>The new register.</returns>
    private static ushort Next(ReadOnlySpan<ushort> table, ushort register, byte value) =>
        (ushort)((register << ByteBits) ^ table[(register >> ByteBits) ^ value]);

    /// <summary>Feeds the first bits of a byte to the register, one at a time.</summary>
    /// <param name="register">The register.</param>
    /// <param name="value">The byte.</param>
    /// <param name="bits">The bits to feed, from the top of the byte.</param>
    /// <returns>The new register.</returns>
    private static ushort Tail(ushort register, byte value, int bits)
    {
        for (var index = 0; index < bits; index++)
        {
            var feedback = (register >> TopBitShift) ^ ((value >> (ByteBits - 1 - index)) & 1);
            register = (ushort)(register << 1);
            if ((feedback & 1) != 0)
            {
                register ^= Polynomial;
            }
        }

        return register;
    }

    /// <summary>Builds the table: the register after a byte is fed to an empty one.</summary>
    /// <returns>The table.</returns>
    private static ushort[] BuildTable()
    {
        var table = new ushort[ByteValues];
        for (var value = 0; value < table.Length; value++)
        {
            var register = value << ByteBits;
            for (var bit = 0; bit < ByteBits; bit++)
            {
                register = (register & TopBit) != 0 ? (register << 1) ^ Polynomial : register << 1;
            }

            table[value] = (ushort)register;
        }

        return table;
    }
}
