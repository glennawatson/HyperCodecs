// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Fits;

/// <summary>Packs and expands two adjacent HCOMPRESS groups per SIMD batch.</summary>
internal static class FitsHCompressMaskVectors
{
    /// <summary>The upper row's mask bits across the two encoded bytes.</summary>
    private static readonly Vector256<long> UpperBits = Vector256.Create(0x8L, 0x4L, 0x800L, 0x400L);

    /// <summary>The lower row's mask bits across the two encoded bytes.</summary>
    private static readonly Vector256<long> LowerBits = Vector256.Create(0x2L, 0x1L, 0x200L, 0x100L);

    /// <summary>Reads four coefficient positions per row and writes two occupancy bytes together.</summary>
    /// <param name="upper">The upper coefficient row.</param>
    /// <param name="lower">The lower coefficient row, or empty.</param>
    /// <param name="masks">Space for the result groups.</param>
    /// <param name="bit">The coefficient bit to pack.</param>
    /// <returns>The number of columns consumed in each row.</returns>
    internal static int Pack(ReadOnlySpan<long> upper, ReadOnlySpan<long> lower, Span<byte> masks, int bit)
    {
        const int LowPair = 0x3;
        const int HighPair = 0xC;
        const int UpperShift = 2;
        const int SecondByteShift = 8;
        const int LowerSecondShift = 6;
        var test = Vector256.Create(1L << bit);
        var count = Vector256<long>.Count;
        ref var top = ref MemoryMarshal.GetReference(upper);
        ref var bottom = ref MemoryMarshal.GetReference(lower);
        var index = 0;
        for (; index <= upper.Length - count; index += count)
        {
            var topBits = GroupBits(Vector256.LoadUnsafe(ref top, (nuint)index), test);
            var bottomBits = lower.IsEmpty ? 0U : GroupBits(Vector256.LoadUnsafe(ref bottom, (nuint)index), test);
            var packed = ((topBits & LowPair) << UpperShift) | (bottomBits & LowPair) | ((topBits & HighPair) << SecondByteShift) | ((bottomBits & HighPair) << LowerSecondShift);
            BinaryPrimitives.WriteUInt16LittleEndian(masks[(index >> 1)..], (ushort)packed);
        }

        return index;
    }

    /// <summary>Expands two mask bytes at once and merges one coefficient bit across four lanes.</summary>
    /// <param name="masks">The encoded occupancy row.</param>
    /// <param name="upper">The upper coefficient row.</param>
    /// <param name="lower">The lower coefficient row, or empty.</param>
    /// <param name="bit">The coefficient bit to restore.</param>
    /// <returns>The number of columns modified in each row.</returns>
    internal static int Apply(ReadOnlySpan<byte> masks, Span<long> upper, Span<long> lower, int bit)
    {
        var place = Vector256.Create(1L << bit);
        var count = Vector256<long>.Count;
        ref var top = ref MemoryMarshal.GetReference(upper);
        ref var bottom = ref MemoryMarshal.GetReference(lower);
        var index = 0;
        for (; index <= upper.Length - count; index += count)
        {
            var packed = Vector256.Create((long)BinaryPrimitives.ReadUInt16LittleEndian(masks[(index >> 1)..]));
            SetBits(ref top, (nuint)index, packed, UpperBits, place);
            if (lower.IsEmpty)
            {
                continue;
            }

            SetBits(ref bottom, (nuint)index, packed, LowerBits, place);
        }

        return index;
    }

    /// <summary>Extracts the tested bits and puts each pixel pair into wire order.</summary>
    /// <param name="values">Four neighboring coefficients.</param>
    /// <param name="test">The bit mask broadcast to every lane.</param>
    /// <returns>The four occupancy bits with each pair reversed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint GroupBits(Vector256<long> values, Vector256<long> test)
    {
        const uint Even = 0x5;
        const uint Odd = 0xA;
        var bits = Vector256.ExtractMostSignificantBits(Vector256.Equals(values & test, test));
        return ((bits & Even) << 1) | ((bits & Odd) >> 1);
    }

    /// <summary>Adds the currently decoded bit only where a packed mask marks it present.</summary>
    /// <param name="row">The start of the output coefficient row.</param>
    /// <param name="index">The first lane's coefficient index.</param>
    /// <param name="packed">Two packed group masks broadcast to every lane.</param>
    /// <param name="tests">The mask bit to test in each lane.</param>
    /// <param name="place">The coefficient bit to set in each lane.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SetBits(ref long row, nuint index, Vector256<long> packed, Vector256<long> tests, Vector256<long> place)
    {
        var previous = Vector256.LoadUnsafe(ref row, index);
        var occupied = Vector256.Equals(packed & tests, tests);
        (previous | (occupied & place)).StoreUnsafe(ref row, index);
    }
}
