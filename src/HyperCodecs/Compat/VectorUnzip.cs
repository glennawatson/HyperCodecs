// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
#if !NET11_0_OR_GREATER
using System.Runtime.Intrinsics.X86;
#endif

namespace HyperCodecs.Compat;

    /// <summary>Separates interleaved lanes into two sets of vectors.</summary>
internal static class VectorUnzip
{
    /// <summary>Selects the even byte, word, or double-word lanes from a pair of vectors.</summary>
    /// <typeparam name="T">The byte, unsigned short, unsigned integer, or unsigned long lane type.</typeparam>
    /// <param name="left">The first vector.</param>
    /// <param name="right">The second vector.</param>
    /// <returns>The even lanes in input order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<T> EvenLanes<T>(Vector128<T> left, Vector128<T> right)
        where T : unmanaged
    {
#if NET11_0_OR_GREATER
        return Vector128.UnzipEven(left, right);
#else
        if (typeof(T) == typeof(ulong))
        {
            return Vector128.Create(left.AsUInt64().GetLower(), right.AsUInt64().GetLower()).As<ulong, T>();
        }

        if (typeof(T) == typeof(uint))
        {
            return EvenDoubleWords(left.AsUInt32(), right.AsUInt32()).As<uint, T>();
        }

        if (typeof(T) == typeof(byte))
        {
            SeparateBytes(left.AsByte(), right.AsByte(), out var even, out _);
            return even.As<byte, T>();
        }

        var mask = Vector128.Create((ushort)0, 0x2, 0x4, 0x6, 0, 0, 0, 0);
        return Vector128.Create(Vector128.Shuffle(left.AsUInt16(), mask).GetLower(), Vector128.Shuffle(right.AsUInt16(), mask).GetLower()).As<ushort, T>();
#endif
    }

    /// <summary>Selects the even 32-bit lanes from two vectors in order.</summary>
    /// <param name="left">The first four lanes.</param>
    /// <param name="right">The last four lanes.</param>
    /// <returns>The four selected lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> EvenDoubleWords(Vector128<uint> left, Vector128<uint> right) =>
#if NET11_0_OR_GREATER
        Vector128.UnzipEven(left, right);
#else
        Sse.IsSupported
            ? Sse.Shuffle(left.AsSingle(), right.AsSingle(), 0x88).AsUInt32()
            : Vector128.Create(Vector128.Shuffle(left, Vector128.Create(0U, 0x2U, 0U, 0U)).GetLower(), Vector128.Shuffle(right, Vector128.Create(0U, 0x2U, 0U, 0U)).GetLower());
#endif

    /// <summary>Separates two vectors of interleaved four-byte pixels.</summary>
    /// <param name="left">The first four samples.</param>
    /// <param name="right">The last four samples.</param>
    /// <param name="even">The first pixel of each pair.</param>
    /// <param name="odd">The second pixel of each pair.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void SeparateDoubleWords(Vector128<byte> left, Vector128<byte> right, out Vector128<byte> even, out Vector128<byte> odd)
    {
        even = EvenDoubleWords(left.AsUInt32(), right.AsUInt32()).AsByte();
#if NET11_0_OR_GREATER
        odd = Vector128.UnzipOdd(left.AsUInt32(), right.AsUInt32()).AsByte();
#else
        const byte OddLanes = 0xDD;
        var mask = Vector128.Create(1U, 0x3U, 0U, 0U);
        odd = Sse.IsSupported
            ? Sse.Shuffle(left.AsSingle(), right.AsSingle(), OddLanes).AsByte()
            : Vector128.Create(Vector128.Shuffle(left.AsUInt32(), mask).GetLower(), Vector128.Shuffle(right.AsUInt32(), mask).GetLower()).AsByte();
#endif
    }

    /// <summary>Separates sixteen two-byte samples into the two byte positions.</summary>
    /// <param name="left">The first eight samples.</param>
    /// <param name="right">The last eight samples.</param>
    /// <param name="even">The first byte of each sample.</param>
    /// <param name="odd">The second byte of each sample.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void SeparateBytes(Vector128<byte> left, Vector128<byte> right, out Vector128<byte> even, out Vector128<byte> odd)
    {
#if NET11_0_OR_GREATER
        even = Vector128.UnzipEven(left, right);
        odd = Vector128.UnzipOdd(left, right);
#else
        const int BitsPerByte = 8;
        var first = left.AsUInt16();
        var second = right.AsUInt16();
        var low = Vector128.Narrow(first, second);
        var high = Vector128.Narrow(first >>> BitsPerByte, second >>> BitsPerByte);
        even = BitConverter.IsLittleEndian ? low : high;
        odd = BitConverter.IsLittleEndian ? high : low;
#endif
    }

    /// <summary>Separates a vector pair into even and odd lanes of the given byte width.</summary>
    /// <param name="left">The first vector.</param>
    /// <param name="right">The second vector.</param>
    /// <param name="width">The lane width in bytes.</param>
    /// <param name="even">Receives even lanes of both vectors in order.</param>
    /// <param name="odd">Receives odd lanes of both vectors in order.</param>
    internal static void Separate(Vector128<byte> left, Vector128<byte> right, int width, out Vector128<byte> even, out Vector128<byte> odd)
    {
        if (width == sizeof(uint))
        {
            SeparateDoubleWords(left, right, out even, out odd);
            return;
        }

        if (width == sizeof(ulong))
        {
            var first = left.AsUInt64();
            var second = right.AsUInt64();
            even = EvenLanes(first, second).AsByte();
            odd = Vector128.Create(first.GetUpper(), second.GetUpper()).AsByte();
            return;
        }

#if NET11_0_OR_GREATER
        switch (width)
        {
            case sizeof(ushort):
            {
                even = Vector128.UnzipEven(left.AsUInt16(), right.AsUInt16()).AsByte();
                odd = Vector128.UnzipOdd(left.AsUInt16(), right.AsUInt16()).AsByte();
                break;
            }

            default:
            {
                SeparateBytes(left, right, out even, out odd);
                break;
            }
        }
#else
        if (width == 1)
        {
            SeparateBytes(left, right, out even, out odd);
            return;
        }

        var evenMask = Vector128.Create((byte)0x00, 0x01, 0x04, 0x05, 0x08, 0x09, 0x0C, 0x0D, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);

        // Only the lower half of each shuffled vector contributes to the result.
        var oddMask = evenMask + Vector128.Create((byte)width);
        even = Vector128.Create(Vector128.Shuffle(left, evenMask).GetLower(), Vector128.Shuffle(right, evenMask).GetLower());
        odd = Vector128.Create(Vector128.Shuffle(left, oddMask).GetLower(), Vector128.Shuffle(right, oddMask).GetLower());
#endif
    }
}
