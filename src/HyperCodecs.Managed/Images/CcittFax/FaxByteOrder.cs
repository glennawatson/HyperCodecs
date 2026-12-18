// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images;

/// <summary>Reverses the bit order within packed fax bytes.</summary>
internal static class FaxByteOrder
{
    /// <summary>The low four bits of a byte.</summary>
    private const byte NibbleMask = 0x0F;

    /// <summary>The low bit of each adjacent pair in a packed word.</summary>
    private const uint WordBitMask = 0x5555_5555;

    /// <summary>The low pair of each four-bit group in a packed word.</summary>
    private const uint WordPairMask = 0x3333_3333;

    /// <summary>The low four bits of each byte in a packed word.</summary>
    private const uint WordNibbleMask = 0x0F0F_0F0F;

    /// <summary>The distance between adjacent pairs.</summary>
    private const int PairShift = 2;

    /// <summary>The distance between adjacent groups of four bits.</summary>
    private const int NibbleShift = 4;

    /// <summary>Reversed high nibbles placed in the low four bits.</summary>
    private static readonly Vector128<byte> LowLookup = Vector128.Create((byte)0x00, 0x08, 0x04, 0x0C, 0x02, 0x0A, 0x06, 0x0E, 0x01, 0x09, 0x05, 0x0D, 0x03, 0x0B, 0x07, 0x0F);

    /// <summary>Reversed low nibbles placed in the high four bits.</summary>
    private static readonly Vector128<byte> HighLookup = LowLookup << NibbleShift;

    /// <summary>Reverses one byte without changing the byte's position in the stream.</summary>
    /// <param name="value">The byte to reverse.</param>
    /// <returns>The bits in reverse order.</returns>
    internal static byte Reverse(byte value) => (byte)Reverse((uint)value);

    /// <summary>Reverses each byte in a packed word without moving the bytes.</summary>
    /// <param name="value">The four bytes to reverse.</param>
    /// <returns>The word with reversed bits within each byte.</returns>
    internal static uint Reverse(uint value)
    {
        var bits = ((value & WordBitMask) << 1) | ((value >> 1) & WordBitMask);
        bits = ((bits & WordPairMask) << PairShift) | ((bits >> PairShift) & WordPairMask);
        return ((bits & WordNibbleMask) << NibbleShift) | ((bits >> NibbleShift) & WordNibbleMask);
    }

    /// <summary>Reverses the bits of all supplied bytes in place.</summary>
    /// <param name="bytes">The bytes to reverse.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Reverse(Span<byte> bytes) => Reverse(bytes, bytes, 0);

    /// <summary>Copies bytes while reversing the bits of each byte in place or to a separate buffer.</summary>
    /// <param name="source">The source bytes.</param>
    /// <param name="destination">The destination of equal length.</param>
    /// <param name="polarity">Exclusive or mask applied after reversing the bits.</param>
    internal static void Reverse(ReadOnlySpan<byte> source, Span<byte> destination, byte polarity)
    {
        var processed = 0;
        if (Avx2.IsSupported && source.Length >= Vector256<byte>.Count)
        {
            processed = ReverseWide(source, destination, polarity);
        }
        else if (Vector128.IsHardwareAccelerated && source.Length >= Vector128<byte>.Count)
        {
            processed = ReverseVectors(source, destination, polarity);
        }

        for (var index = processed; index < source.Length; index++)
        {
            destination[index] = (byte)(Reverse(source[index]) ^ polarity);
        }
    }

    /// <summary>Reverses 32 bytes at a time with lane-local nibble shuffles.</summary>
    /// <param name="source">The span containing the source vectors.</param>
    /// <param name="destination">The span receiving the reversed vectors.</param>
    /// <param name="polarity">Exclusive or mask applied after reversing the bits.</param>
    /// <returns>The number of bytes processed.</returns>
    private static int ReverseWide(ReadOnlySpan<byte> source, Span<byte> destination, byte polarity)
    {
        var values = MemoryMarshal.Cast<byte, Vector256<byte>>(source);
        var output = MemoryMarshal.Cast<byte, Vector256<byte>>(destination);
        var nibble = Vector256.Create(NibbleMask);
        var lowLookup = Vector256.Create(LowLookup, LowLookup);
        var highLookup = Vector256.Create(HighLookup, HighLookup);
        var exclusiveOr = Vector256.Create(polarity);
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            var high = Vector256.ShiftRightLogical(value.AsUInt16(), NibbleShift).AsByte() & nibble;
            output[index] = (Avx2.Shuffle(highLookup, value & nibble) | Avx2.Shuffle(lowLookup, high)) ^ exclusiveOr;
        }

        return values.Length * Vector256<byte>.Count;
    }

    /// <summary>Reverses the complete vectors, leaving a partial final vector for the scalar loop.</summary>
    /// <param name="source">The span containing the source vectors.</param>
    /// <param name="destination">The span receiving the reversed vectors.</param>
    /// <param name="polarity">Exclusive or mask applied after reversing the bits.</param>
    /// <returns>The number of bytes processed.</returns>
    private static int ReverseVectors(ReadOnlySpan<byte> source, Span<byte> destination, byte polarity)
    {
        var values = MemoryMarshal.Cast<byte, Vector128<byte>>(source);
        var output = MemoryMarshal.Cast<byte, Vector128<byte>>(destination);
        var nibble = Vector128.Create(NibbleMask);
        var exclusiveOr = Vector128.Create(polarity);
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            var high = Vector128.ShiftRightLogical(value.AsUInt16(), NibbleShift).AsByte() & nibble;
            output[index] = (Vector128.Shuffle(HighLookup, value & nibble) | Vector128.Shuffle(LowLookup, high)) ^ exclusiveOr;
        }

        return values.Length * Vector128<byte>.Count;
    }
}
