// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Checksums;

/// <summary>Computes the Adler-32 checksum specified in RFC 1950 §2.2.</summary>
internal static class Adler32
{
    /// <summary>The largest prime below 2^16.</summary>
    private const uint Prime = 65_521;

    /// <summary>The number of bits occupied by each sum in the checksum.</summary>
    private const int HalfBits = 16;

    /// <summary>The longest group that cannot overflow either sum before the next modulo.</summary>
    private const int ReduceBytes = 5_552;

    /// <summary>The number of bytes in one vector of byte lanes.</summary>
    private const int VectorBytes = 16;

    /// <summary>The number of vectors that keep both accumulated sums within unsigned 16-bit lanes.</summary>
    private const int VectorsPerGroup = 16;

    /// <summary>The number of bytes checked before reducing the vector lanes.</summary>
    private const int VectorGroupBytes = VectorBytes * VectorsPerGroup;

    /// <summary>Gets the contribution of the first eight bytes of a 16-byte chunk.</summary>
    private static Vector128<ushort> HighWeights => Vector128.Create((ushort)0x10, 0x0F, 0x0E, 0x0D, 0x0C, 0x0B, 0x0A, 0x09);

    /// <summary>Gets the contribution of the last eight bytes of a 16-byte chunk.</summary>
    private static Vector128<ushort> LowWeights => Vector128.Create((ushort)0x08, 0x07, 0x06, 0x05, 0x04, 0x03, 0x02, 0x01);

    /// <summary>Computes the checksum of uncompressed bytes.</summary>
    /// <param name="source">The bytes to check.</param>
    /// <param name="token">Cancels between bounded groups.</param>
    /// <returns>The two reduced sums packed in wire order.</returns>
    internal static uint Compute(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var first = 1U;
        var second = 0U;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, ReduceBytes);
            Sum(source[..length], ref first, ref second);
            first %= Prime;
            second %= Prime;
            source = source[length..];
        }

        return (second << HalfBits) | first;
    }

    /// <summary>Sums a group with no intermediate reduction, processing sixteen bytes at a time when supported.</summary>
    /// <param name="bytes">The group of uncompressed bytes.</param>
    /// <param name="first">The running sum of the bytes, with an initial bias of one.</param>
    /// <param name="second">The running sum of every intermediate first sum.</param>
    private static void Sum(ReadOnlySpan<byte> bytes, ref uint first, ref uint second)
    {
        var index = 0;
        var a = first;
        var b = second;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= bytes.Length - VectorGroupBytes; index += VectorGroupBytes)
            {
                SumVectors(bytes.Slice(index, VectorGroupBytes), ref a, ref b);
            }

            for (; index <= bytes.Length - VectorBytes; index += VectorBytes)
            {
                var vector = Vector128.LoadUnsafe(in bytes[index]);
                var low = Vector128.WidenLower(vector);
                var high = Vector128.WidenUpper(vector);
                b += (VectorBytes * a) + Vector128.Sum((low * HighWeights) + (high * LowWeights));
                a += Vector128.Sum(low + high);
            }
        }

        for (; index < bytes.Length; index++)
        {
            a += bytes[index];
            b += a;
        }

        first = a;
        second = b;
    }

    /// <summary>Accumulates a full SIMD group before reducing the lanes to scalar Adler sums.</summary>
    /// <param name="bytes">Exactly one group of consecutive bytes.</param>
    /// <param name="first">The biased sum of earlier bytes.</param>
    /// <param name="second">The sum of the earlier prefix sums.</param>
    private static void SumVectors(ReadOnlySpan<byte> bytes, ref uint first, ref uint second)
    {
        var low = Vector128<ushort>.Zero;
        var high = low;
        var preceding = low;
        for (var index = 0; index < bytes.Length; index += VectorBytes)
        {
            // Each vector's preceding sum contributes once for every byte in that vector.
            preceding += low + high;
            var vector = Vector128.LoadUnsafe(in bytes[index]);
            low += Vector128.WidenLower(vector);
            high += Vector128.WidenUpper(vector);
        }

        second += (VectorGroupBytes * first) + (VectorBytes * SumWide(preceding)) + SumWide(low * HighWeights) + SumWide(high * LowWeights);
        first += SumWide(low + high);
    }

    /// <summary>Reduces the lanes without truncating a sum larger than 65,535.</summary>
    /// <param name="values">The accumulated unsigned lane totals.</param>
    /// <returns>The full sum of the lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint SumWide(Vector128<ushort> values) => Vector128.Sum(Vector128.WidenLower(values) + Vector128.WidenUpper(values));
}
