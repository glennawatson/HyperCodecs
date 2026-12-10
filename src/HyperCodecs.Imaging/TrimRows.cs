// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Finds the first or last pixel of a row that differs from a background, 32 bytes at a time.</summary>
internal static class TrimRows
{
    /// <summary>The shift from a byte index to a pixel index.</summary>
    private const int PixelShift = 2;

    /// <summary>Finds the first pixel that differs from the background.</summary>
    /// <param name="row">The row's bytes.</param>
    /// <param name="test">The background and tolerance.</param>
    /// <returns>The pixel's index, or -1 when every pixel is background.</returns>
    internal static int FirstDiffering(ReadOnlySpan<byte> row, TrimTest test)
    {
        ref var start = ref MemoryMarshal.GetReference(row);
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var background = Vector256.Create(test.Word).AsByte();
            var tolerance = Vector256.Create(test.Tolerance);
            for (; index <= row.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                var mask = Differing(Vector256.LoadUnsafe(ref start, (nuint)index), background, tolerance);
                if (mask != 0)
                {
                    return (index + BitOperations.TrailingZeroCount(mask)) >> PixelShift;
                }
            }
        }

        for (; index < row.Length; index += FramePixel.Bytes)
        {
            if (Differs(row.Slice(index, FramePixel.Bytes), test))
            {
                return index >> PixelShift;
            }
        }

        return -1;
    }

    /// <summary>Finds the last pixel that differs from the background.</summary>
    /// <param name="row">The row's bytes.</param>
    /// <param name="test">The background and tolerance.</param>
    /// <returns>The pixel's index, or -1 when every pixel is background.</returns>
    internal static int LastDiffering(ReadOnlySpan<byte> row, TrimTest test)
    {
        ref var start = ref MemoryMarshal.GetReference(row);
        var end = row.Length;
        if (Vector256.IsHardwareAccelerated)
        {
            var background = Vector256.Create(test.Word).AsByte();
            var tolerance = Vector256.Create(test.Tolerance);
            for (; end >= Vector256<byte>.Count; end -= Vector256<byte>.Count)
            {
                var mask = Differing(Vector256.LoadUnsafe(ref start, (nuint)(end - Vector256<byte>.Count)), background, tolerance);
                if (mask != 0)
                {
                    return (end - Vector256<byte>.Count + (int)(uint.Log2(mask))) >> PixelShift;
                }
            }
        }

        for (end -= FramePixel.Bytes; end >= 0; end -= FramePixel.Bytes)
        {
            if (Differs(row.Slice(end, FramePixel.Bytes), test))
            {
                return end >> PixelShift;
            }
        }

        return -1;
    }

    /// <summary>Gets one bit per byte that differs from the background by more than the tolerance.</summary>
    /// <param name="pixels">Eight pixels.</param>
    /// <param name="background">The background, repeated.</param>
    /// <param name="tolerance">The tolerance, repeated.</param>
    /// <returns>The bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Differing(Vector256<byte> pixels, Vector256<byte> background, Vector256<byte> tolerance)
    {
        var difference = Vector256.Max(pixels, background) - Vector256.Min(pixels, background);
        return Vector256.GreaterThan(difference, tolerance).ExtractMostSignificantBits();
    }

    /// <summary>Tests one pixel.</summary>
    /// <param name="pixel">The pixel's bytes.</param>
    /// <param name="test">The background and tolerance.</param>
    /// <returns>Whether any channel differs by more than the tolerance.</returns>
    private static bool Differs(ReadOnlySpan<byte> pixel, TrimTest test)
    {
        // The word is laid out as the pixel sits in memory, so its bytes compare channel for channel on any byte order.
        Span<byte> background = stackalloc byte[FramePixel.Bytes];
        MemoryMarshal.Write(background, test.Word);
        for (var channel = 0; channel < FramePixel.Bytes; channel++)
        {
            if (Math.Abs(pixel[channel] - background[channel]) > test.Tolerance)
            {
                return true;
            }
        }

        return false;
    }
}
