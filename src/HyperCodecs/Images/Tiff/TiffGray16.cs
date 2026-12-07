// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>Normalizes unsigned 16-bit gray samples to bytes without changing the scalar rounding rule.</summary>
internal static class TiffGray16
{
    /// <summary>The divisor between full-range 16-bit and 8-bit samples.</summary>
    private const int ScaleDivisor = ushort.MaxValue / byte.MaxValue;

    /// <summary>The bias for rounding to the nearest byte value.</summary>
    private const ushort Round = ScaleDivisor / sizeof(ushort);

    /// <summary>Converts one visible row, in either file byte order.</summary>
    /// <param name="source">The two-byte gray samples.</param>
    /// <param name="destination">The corresponding byte samples.</param>
    /// <param name="littleEndian">Whether the encoded row is little endian.</param>
    /// <param name="invert">Whether the source represents white as zero.</param>
    internal static void Write(ReadOnlySpan<byte> source, Span<byte> destination, bool littleEndian, bool invert)
    {
        var mask = invert ? byte.MaxValue : (byte)0;
        var index = 0;
        if (Vector.IsHardwareAccelerated && destination.Length >= Vector<byte>.Count)
        {
            index = WriteVectors(source, destination, littleEndian != BitConverter.IsLittleEndian, mask);
        }

        for (; index < destination.Length; index++)
        {
            var bytes = source[(index * sizeof(ushort))..];
            var word = littleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
            destination[index] = (byte)(((word + Round) / ScaleDivisor) ^ mask);
        }
    }

    /// <summary>Keeps the high byte of each word, independent of file byte order.</summary>
    /// <param name="source">The two-byte gray samples.</param>
    /// <param name="destination">The corresponding byte samples.</param>
    /// <param name="littleEndian">Whether the encoded row is little endian.</param>
    /// <param name="invert">Whether the source represents white as zero.</param>
    internal static void WriteHighBytes(ReadOnlySpan<byte> source, Span<byte> destination, bool littleEndian, bool invert)
    {
        var mask = invert ? byte.MaxValue : (byte)0;
        var index = 0;
        if (Vector.IsHardwareAccelerated && destination.Length >= Vector<byte>.Count)
        {
            index = WriteHighVectors(source, destination, littleEndian == BitConverter.IsLittleEndian, mask);
        }

        var highOffset = littleEndian ? 1 : 0;
        for (; index < destination.Length; index++)
        {
            destination[index] = (byte)(source[(index * sizeof(ushort)) + highOffset] ^ mask);
        }
    }

    /// <summary>Extracts the high byte from two input vectors per output block.</summary>
    /// <param name="source">The encoded gray words.</param>
    /// <param name="destination">The visible gray row.</param>
    /// <param name="shiftWords">Whether the file's high byte is the high byte of the native word.</param>
    /// <param name="mask">The byte polarity mask.</param>
    /// <returns>The number of pixels written.</returns>
    private static int WriteHighVectors(ReadOnlySpan<byte> source, Span<byte> destination, bool shiftWords, byte mask)
    {
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var output = ref MemoryMarshal.GetReference(destination);
        var polarity = new Vector<byte>(mask);
        var width = Vector<byte>.Count;
        var shift = shiftWords ? TiffSampleLayout.ByteBits : 0;
        var index = 0;
        for (; index <= destination.Length - width; index += width)
        {
            var offset = (nuint)(index * sizeof(ushort));
            var left = Vector.AsVectorUInt16(Vector.LoadUnsafe(ref input, offset));
            var right = Vector.AsVectorUInt16(Vector.LoadUnsafe(ref input, offset + (nuint)width));
            var pixels = Vector.Narrow(left >>> shift, right >>> shift) ^ polarity;
            pixels.StoreUnsafe(ref output, (nuint)index);
        }

        return index;
    }

    /// <summary>Normalizes complete vectors and returns the number of pixels written.</summary>
    /// <param name="source">The encoded gray words.</param>
    /// <param name="destination">The packed gray bytes.</param>
    /// <param name="swap">Whether to swap the bytes in every source word.</param>
    /// <param name="mask">The byte polarity mask.</param>
    /// <returns>The first remaining pixel index.</returns>
    private static int WriteVectors(ReadOnlySpan<byte> source, Span<byte> destination, bool swap, byte mask)
    {
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var output = ref MemoryMarshal.GetReference(destination);
        var polarity = new Vector<byte>(mask);
        var width = Vector<byte>.Count;
        var index = 0;
        for (; index <= destination.Length - width; index += width)
        {
            var offset = (nuint)(index * sizeof(ushort));
            var low = Vector.AsVectorUInt16(Vector.LoadUnsafe(ref input, offset));
            var high = Vector.AsVectorUInt16(Vector.LoadUnsafe(ref input, offset + (nuint)width));
            var pixels = Vector.Narrow(Scale(low, swap), Scale(high, swap)) ^ polarity;
            pixels.StoreUnsafe(ref output, (nuint)index);
        }

        return index;
    }

    /// <summary>Rounds a vector of unsigned words to byte-valued lanes.</summary>
    /// <param name="words">The encoded gray words.</param>
    /// <param name="swap">Whether their byte order differs from native order.</param>
    /// <returns>The rounded lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<ushort> Scale(Vector<ushort> words, bool swap)
    {
        const int ByteBits = TiffSampleLayout.ByteBits;
        if (swap)
        {
            words = (words >> ByteBits) | (words << ByteBits);
        }

        // The clamped high values already round to 255. For all remaining values,
        // subtracting the high byte before shifting gives exact division by 257.
        var biased = Vector.Min(words, new(ushort.MaxValue - Round)) + Vector.Create(Round);
        return (biased - (biased >> ByteBits)) >> ByteBits;
    }
}
