// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Reconstructs spans of RGB24 Paeth bytes whose upper predictors are constant by channel.</summary>
internal static class PngPaethRedGreenBlue24
{
    /// <summary>The byte distance between consecutive samples of the same channel.</summary>
    internal const int PixelBytes = 3;

    /// <summary>The minimum run length worth using vector prefix sums.</summary>
    private const int MinimumRun = sizeof(ulong);

    /// <summary>Shifts the accumulated bytes one pixel forward.</summary>
    private static readonly Vector128<byte> ShiftPixel = Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C);

    /// <summary>Shifts the accumulated bytes two pixels forward.</summary>
    private static readonly Vector128<byte> ShiftPair = Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09);

    /// <summary>Shifts the accumulated bytes four pixels forward.</summary>
    private static readonly Vector128<byte> ShiftQuad = Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03);

    /// <summary>Repeats the three samples immediately before the run.</summary>
    private static readonly Vector128<byte> Seed = Vector128.Create((byte)0x00, 0x01, 0x02, 0x00, 0x01, 0x02, 0x00, 0x01, 0x02, 0x00, 0x01, 0x02, 0x00, 0x01, 0x02, 0x00);

    /// <summary>Identifies which lanes precede the first change in the preceding row.</summary>
    private static readonly Vector128<byte> Indices = Vector128.Create((byte)0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F);

    /// <summary>Uses a channel-wise prefix sum where Paeth reduces to its left predictor (PNG 2003, 9.4).</summary>
    /// <param name="row">A nonempty row of complete RGB24 pixels to restore in place.</param>
    /// <param name="above">The matching reconstructed row above it.</param>
    /// <param name="start">The first byte still encoded.</param>
    internal static void Decode(Span<byte> row, ReadOnlySpan<byte> above, int start)
    {
        if (start == 0)
        {
            PngFilters.Up(row[..PixelBytes], above[..PixelBytes], vectorize: false);
        }

        ref var upper = ref MemoryMarshal.GetReference(above);
        ref var current = ref MemoryMarshal.GetReference(row);
        var width = Vector128<byte>.Count;
        var offset = Math.Max(start, PixelBytes);
        while (offset <= row.Length - width)
        {
            var corner = (nuint)(offset - PixelBytes);
            var same = Vector128.Equals(Vector128.LoadUnsafe(ref upper, (nuint)offset), Vector128.LoadUnsafe(ref upper, corner));
            var matches = BitOperations.TrailingZeroCount(~same.ExtractMostSignificantBits());
            if (matches >= MinimumRun)
            {
                AddRun(ref current, (nuint)offset, corner, (byte)matches);
                offset += matches;
            }
            else
            {
                var end = offset + MinimumRun;
                PngFilters.PaethTail(row[..end], above, PixelBytes, offset);
                offset = end;
            }
        }

        PngFilters.PaethTail(row, above, PixelBytes, offset);
    }

    /// <summary>Adds the residuals independently by channel and preserves bytes after the run.</summary>
    /// <param name="row">A reference to the start of the encoded and decoded row.</param>
    /// <param name="offset">The first byte of the run.</param>
    /// <param name="left">The three reconstructed samples preceding the run.</param>
    /// <param name="count">The number of safe prefix lanes.</param>
    private static void AddRun(ref byte row, nuint offset, nuint left, byte count)
    {
        var encoded = Vector128.LoadUnsafe(ref row, offset);
        var sums = encoded + Vector128.Shuffle(encoded, ShiftPixel);
        sums += Vector128.Shuffle(sums, ShiftPair);
        sums += Vector128.Shuffle(sums, ShiftQuad);
        sums += Vector128.Shuffle(Vector128.LoadUnsafe(ref row, left), Seed);
        Vector128.ConditionalSelect(Vector128.LessThan(Indices, Vector128.Create(count)), sums, encoded).StoreUnsafe(ref row, offset);
    }
}
