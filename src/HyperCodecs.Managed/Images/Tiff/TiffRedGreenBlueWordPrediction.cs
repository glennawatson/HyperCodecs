// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Reconstructs TIFF Predictor 2 for interleaved 16-bit triples using three independent prefix sums.</summary>
internal static class TiffRedGreenBlueWordPrediction
{
    /// <summary>The number of independent prediction chains.</summary>
    internal const int Channels = 3;

    /// <summary>The number of bits shifted between the two bytes of a word.</summary>
    private const int ByteBits = 8;

    /// <summary>Retains just the previous three reconstructed samples.</summary>
    private static readonly Vector128<ushort> Seed = Vector128.Create((ushort)0xFFFF, 0xFFFF, 0xFFFF, 0, 0, 0, 0, 0);

    /// <summary>Shifts prefix sums forward by one pixel.</summary>
    private static readonly Vector128<byte> OnePixel = Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09);

    /// <summary>Shifts prefix sums forward by two pixels.</summary>
    private static readonly Vector128<byte> TwoPixels = Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03);

    /// <summary>Moves the last three reconstructed words into the next block's starting lanes.</summary>
    private static readonly Vector128<byte> Next = Vector128.Create((byte)0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Adds stored differences to the previous words until fewer than one vector remains.</summary>
    /// <param name="row">The encoded sample row in file byte order.</param>
    /// <param name="swap">Whether file order differs from native order.</param>
    /// <returns>The index of the first sample that still needs decoding.</returns>
    internal static int Reverse(Span<ushort> row, bool swap)
    {
        ref var start = ref MemoryMarshal.GetReference(row);
        var width = Vector128<ushort>.Count;
        var offset = Channels;
        if (offset > row.Length - width)
        {
            return offset;
        }

        var carry = Vector128.LoadUnsafe(ref start) & Seed;
        carry = swap ? SwapBytes(carry) : carry;
        for (; offset <= row.Length - width; offset += width)
        {
            var differences = Vector128.LoadUnsafe(ref start, (nuint)offset);
            var prefix = (swap ? SwapBytes(differences) : differences) + carry;
            prefix += Vector128.Shuffle(prefix.AsByte(), OnePixel).AsUInt16();
            prefix += Vector128.Shuffle(prefix.AsByte(), TwoPixels).AsUInt16();
            carry = Vector128.Shuffle(prefix.AsByte(), Next).AsUInt16();
            (swap ? SwapBytes(prefix) : prefix).StoreUnsafe(ref start, (nuint)offset);
        }

        return offset;
    }

    /// <summary>Swaps the bytes in every word without changing sample order.</summary>
    /// <param name="words">The words in file or native order.</param>
    /// <returns>The words in the other byte order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<ushort> SwapBytes(Vector128<ushort> words) =>
        Vector128.ShiftLeft(words, ByteBits) | Vector128.ShiftRightLogical(words, ByteBits);
}
