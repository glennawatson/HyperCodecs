// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Computes the seed-zero XXH64 content checksum required by RFC 8878.</summary>
internal static class ZstandardChecksum
{
    /// <summary>The XXH64 prime multiplier 1.</summary>
    private const ulong Prime1 = 0x9E3779B185EBCA87UL;

    /// <summary>The XXH64 prime multiplier 2.</summary>
    private const ulong Prime2 = 0xC2B2AE3D27D4EB4FUL;

    /// <summary>The XXH64 prime multiplier 3.</summary>
    private const ulong Prime3 = 0x165667B19E3779F9UL;

    /// <summary>The XXH64 prime multiplier 4.</summary>
    private const ulong Prime4 = 0x85EBCA77C2B2AE63UL;

    /// <summary>The XXH64 prime multiplier 5.</summary>
    private const ulong Prime5 = 0x27D4EB2F165667C5UL;

    /// <summary>The specified stripe size for this layout.</summary>
    private const int StripeSize = 32;

    /// <summary>The specified third word for this layout.</summary>
    private const int ThirdWord = 16;

    /// <summary>The specified fourth word for this layout.</summary>
    private const int FourthWord = 24;

    /// <summary>The check interval mask used to read the packed bits.</summary>
    private const int CheckIntervalMask = 0x7FFF;

    /// <summary>Returns the low 32 bits of the seed-zero XXH64 digest.</summary>
    /// <param name="source">The decompressed Zstandard frame content.</param>
    /// <param name="token">Cancels checksum computation.</param>
    /// <returns>The checksum as stored by Zstandard.</returns>
    internal static uint LowBits(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var stripes = source.Length & -StripeSize;
        var accumulator = stripes == 0 ? Prime5 : MixStripes(source[..stripes], token);
        var hash = MixTail(unchecked(accumulator + (uint)source.Length), source[stripes..]);
        return unchecked((uint)Avalanche(hash));
    }

    /// <summary>Mixes full stripes in four independent 64-bit lanes.</summary>
    /// <param name="source">The full stripes.</param>
    /// <param name="token">Cancels checksum computation.</param>
    /// <returns>The combined accumulator.</returns>
    private static ulong MixStripes(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var first = unchecked(Prime1 + Prime2);
        var second = Prime2;
        var third = 0UL;
        var fourth = unchecked(0UL - Prime1);
        for (var offset = 0; offset < source.Length; offset += StripeSize)
        {
            if ((offset & CheckIntervalMask) == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            var stripe = source[offset..];
            first = Round(first, BinaryPrimitives.ReadUInt64LittleEndian(stripe));
            second = Round(second, BinaryPrimitives.ReadUInt64LittleEndian(stripe[sizeof(ulong)..]));
            third = Round(third, BinaryPrimitives.ReadUInt64LittleEndian(stripe[ThirdWord..]));
            fourth = Round(fourth, BinaryPrimitives.ReadUInt64LittleEndian(stripe[FourthWord..]));
        }

        const int SecondRotation = 7;
        const int ThirdRotation = 12;
        const int FourthRotation = 18;
        var sum = unchecked(BitOperations.RotateLeft(first, 1) + BitOperations.RotateLeft(second, SecondRotation)
            + BitOperations.RotateLeft(third, ThirdRotation) + BitOperations.RotateLeft(fourth, FourthRotation));
        return Merge(Merge(Merge(Merge(sum, first), second), third), fourth);
    }

    /// <summary>Mixes the bytes beyond the last whole stripe.</summary>
    /// <param name="hash">The accumulator after full stripes and length.</param>
    /// <param name="source">At most 31 remaining bytes.</param>
    /// <returns>The accumulator before the final avalanche.</returns>
    private static ulong MixTail(ulong hash, ReadOnlySpan<byte> source)
    {
        const int WordRotation = 27;
        const int HalfRotation = 23;
        const int ByteRotation = 11;
        unchecked
        {
            while (source.Length >= sizeof(ulong))
            {
                var word = BinaryPrimitives.ReadUInt64LittleEndian(source);
                hash = (BitOperations.RotateLeft(hash ^ Round(0, word), WordRotation) * Prime1) + Prime4;
                source = source[sizeof(ulong)..];
            }

            if (source.Length >= sizeof(uint))
            {
                var half = BinaryPrimitives.ReadUInt32LittleEndian(source);
                hash = (BitOperations.RotateLeft(hash ^ (half * Prime1), HalfRotation) * Prime2) + Prime3;
                source = source[sizeof(uint)..];
            }

            foreach (var value in source)
            {
                hash = BitOperations.RotateLeft(hash ^ (value * Prime5), ByteRotation) * Prime1;
            }
        }

        return hash;
    }

    /// <summary>Updates one XXH64 accumulator.</summary>
    /// <param name="accumulator">The previous lane value.</param>
    /// <param name="value">The next 64-bit word.</param>
    /// <returns>The updated lane value.</returns>
    private static ulong Round(ulong accumulator, ulong value)
    {
        const int LaneRotation = 31;
        return unchecked(BitOperations.RotateLeft(accumulator + (value * Prime2), LaneRotation) * Prime1);
    }

    /// <summary>Mixes an accumulator into the result.</summary>
    /// <param name="hash">The running result.</param>
    /// <param name="accumulator">One completed lane.</param>
    /// <returns>The running result after mixing.</returns>
    private static ulong Merge(ulong hash, ulong accumulator) => unchecked(((hash ^ Round(0, accumulator)) * Prime1) + Prime4);

    /// <summary>Applies the final avalanche to distribute changes across all result bits.</summary>
    /// <param name="hash">The mixed accumulator.</param>
    /// <returns>The final hash.</returns>
    private static ulong Avalanche(ulong hash)
    {
        const int FirstShift = 33;
        const int SecondShift = 29;
        const int ThirdShift = 32;
        hash = unchecked((hash ^ (hash >> FirstShift)) * Prime2);
        hash = unchecked((hash ^ (hash >> SecondShift)) * Prime3);
        return hash ^ (hash >> ThirdShift);
    }
}
