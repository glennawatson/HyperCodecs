// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Locates changing elements in packed T.6 scan lines.</summary>
internal static class FaxSampleChanges
{
    /// <summary>Finds the first sample of a different color, including the supplied position.</summary>
    /// <param name="row">The packed scan line; an empty span represents the imaginary white reference line.</param>
    /// <param name="width">The number of columns, excluding any byte padding.</param>
    /// <param name="position">The first column to search.</param>
    /// <param name="set">Whether the sample bit to search past is set.</param>
    /// <param name="cancellationToken">Cancels searching the scan line.</param>
    /// <returns>The next changing element or the end of the row.</returns>
    internal static int Find(ReadOnlySpan<byte> row, int width, int position, bool set, CancellationToken cancellationToken)
    {
        if (position >= width || row.IsEmpty)
        {
            return width;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var offset = position / FaxBits.BitsPerByte;
        var color = set ? byte.MaxValue : (byte)0;
        var difference = (row[offset] ^ color) & (byte.MaxValue >> (position & FaxBits.ByteMask));
        if (difference == 0)
        {
            offset++;

            var differentByte = FindDifferentByte(row[offset..], color);
            if (differentByte < 0)
            {
                return width;
            }

            offset += differentByte;
            difference = row[offset] ^ color;
        }

        const int leadingWordBits = (sizeof(uint) - 1) * FaxBits.BitsPerByte;
        var change = (offset * FaxBits.BitsPerByte) + (BitOperations.LeadingZeroCount((uint)difference) - leadingWordBits);
        return Math.Min(change, width);
    }

    /// <summary>Finds the first byte that is not uniformly the current color.</summary>
    /// <param name="source">The whole bytes after the starting sample.</param>
    /// <param name="color">A byte containing one color in every sample.</param>
    /// <returns>The index of the byte containing a change, or -1.</returns>
    private static int FindDifferentByte(ReadOnlySpan<byte> source, byte color)
    {
        if (!Vector256.IsHardwareAccelerated || source.Length < Vector256<byte>.Count)
        {
            return source.IndexOfAnyExcept(color);
        }

        var uniform = Vector256.Create(color);
        var last = source.Length - Vector256<byte>.Count;
        ref var start = ref MemoryMarshal.GetReference(source);
        var offset = 0;
        while (true)
        {
            var samples = Vector256.LoadUnsafe(ref start, (nuint)offset);
            var different = ~Vector256.Equals(samples, uniform).ExtractMostSignificantBits();
            if (different != 0)
            {
                return offset + BitOperations.TrailingZeroCount(different);
            }

            if (offset == last)
            {
                return -1;
            }

            // The last vector can overlap verified uniform bytes without reading past the row.
            offset = Math.Min(offset + Vector256<byte>.Count, last);
        }
    }
}
