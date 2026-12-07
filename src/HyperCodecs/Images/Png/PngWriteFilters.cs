// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Computes byte differences against original samples for PNG (2003) section 9.</summary>
internal static class PngWriteFilters
{
    /// <summary>The filter code for left-neighbour prediction.</summary>
    internal const byte Sub = 1;

    /// <summary>The filter code for upper-neighbour prediction.</summary>
    internal const byte Up = 2;

    /// <summary>The filter code for averaged left and upper prediction.</summary>
    internal const byte Average = 3;

    /// <summary>The filter code for left, above and upper-left prediction.</summary>
    internal const byte Paeth = 4;

    /// <summary>Prefixes the filter code only on the first block of a scanline.</summary>
    /// <param name="block">The block that receives the filtered bytes.</param>
    /// <param name="offset">The block's byte offset within the scanline.</param>
    /// <param name="firstRow">Whether the scanline has no previous row in this pass.</param>
    /// <returns>The number of bytes written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int WriteCode(Span<byte> block, int offset, bool firstRow)
    {
        if (offset != 0)
        {
            return 0;
        }

        block[0] = firstRow ? Sub : Paeth;
        return 1;
    }

    /// <summary>Filters a block of one row without discarding the matching neighbours at a block boundary.</summary>
    /// <param name="row">The original bytes of the complete row.</param>
    /// <param name="above">The preceding original row, empty for the first row.</param>
    /// <param name="offset">The offset of the block in the row.</param>
    /// <param name="target">Receives one filtered byte for each byte in the block.</param>
    /// <param name="pixelBytes">The byte distance to the matching sample in the previous pixel.</param>
    /// <param name="vectorize">Whether to use hardware vector operations.</param>
    internal static void Filter(ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, int offset, Span<byte> target, int pixelBytes, bool vectorize)
    {
        if (offset == 0)
        {
            var prefix = row[..pixelBytes];
            if (above.IsEmpty)
            {
                prefix.CopyTo(target);
            }
            else
            {
                ImageByteDifference.Write(prefix, above[..pixelBytes], target[..pixelBytes], vectorize: false);
            }

            offset = pixelBytes;
            target = target[pixelBytes..];
        }

        var leftOffset = offset - pixelBytes;
        var current = row.Slice(offset, target.Length);
        var left = row.Slice(leftOffset, target.Length);
        if (above.IsEmpty)
        {
            ImageByteDifference.Write(current, left, target, vectorize);
        }
        else
        {
            FilterPaeth(current, left, above.Slice(offset, target.Length), above.Slice(leftOffset, target.Length), target, vectorize);
        }
    }

    /// <summary>Writes the differences from the average of left and upper bytes.</summary>
    /// <param name="row">The original row.</param>
    /// <param name="above">The preceding original row, or empty for the first row.</param>
    /// <param name="target">Receives the filtered row.</param>
    /// <param name="stride">The byte distance to the left predictor.</param>
    internal static void FilterAverage(ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, Span<byte> target, int stride)
    {
        var index = 0;
        for (; index < stride; index++)
        {
            target[index] = above.IsEmpty ? row[index] : unchecked((byte)(row[index] - (above[index] >> 1)));
        }

        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= row.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var left = Load(row, index - stride);
                var upper = above.IsEmpty ? Vector128<byte>.Zero : Load(above, index);
                var average = (left & upper) + Vector128.ShiftRightLogical(left ^ upper, 1);
                (Load(row, index) - average).StoreUnsafe(ref MemoryMarshal.GetReference(target), (nuint)index);
            }
        }

        for (; index < row.Length; index++)
        {
            var upper = above.IsEmpty ? 0 : above[index];
            target[index] = unchecked((byte)(row[index] - ((row[index - stride] + upper) >> 1)));
        }
    }

    /// <summary>Writes differences from the Paeth predictor, preserving the specified tie order.</summary>
    /// <param name="current">The source block.</param>
    /// <param name="left">The left neighbour of each sample.</param>
    /// <param name="above">The upper neighbour of each sample.</param>
    /// <param name="corner">The upper-left neighbour of each sample.</param>
    /// <param name="target">Receives the filtered block.</param>
    /// <param name="vectorize">Whether to use the vector loop.</param>
    private static void FilterPaeth(ReadOnlySpan<byte> current, ReadOnlySpan<byte> left, ReadOnlySpan<byte> above, ReadOnlySpan<byte> corner, Span<byte> target, bool vectorize)
    {
        var index = 0;
        if (vectorize)
        {
            for (; index <= target.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var predictor = PredictPaeth(Load(left, index), Load(above, index), Load(corner, index));
                var delta = Load(current, index) - predictor;
                delta.StoreUnsafe(ref MemoryMarshal.GetReference(target), (nuint)index);
            }
        }

        for (; index < target.Length; index++)
        {
            target[index] = unchecked((byte)(current[index] - PngPaeth.Select(left[index], above[index], corner[index])));
        }
    }

    /// <summary>Loads a complete vector from a block that the filter loop has bounded.</summary>
    /// <param name="source">The block.</param>
    /// <param name="index">The first byte in the vector.</param>
    /// <returns>The next vector of samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Load(ReadOnlySpan<byte> source, int index) =>
        Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)index);

    /// <summary>Computes predictors without wrapping the intermediate byte differences.</summary>
    /// <param name="left">The left neighbours.</param>
    /// <param name="above">The upper neighbours.</param>
    /// <param name="corner">The upper-left neighbours.</param>
    /// <returns>The predicted bytes.</returns>
    private static Vector128<byte> PredictPaeth(Vector128<byte> left, Vector128<byte> above, Vector128<byte> corner)
    {
        var lower = PngPaeth.Select(Vector128.WidenLower(left).AsInt16(), Vector128.WidenLower(above).AsInt16(), Vector128.WidenLower(corner).AsInt16());
        var upper = PngPaeth.Select(Vector128.WidenUpper(left).AsInt16(), Vector128.WidenUpper(above).AsInt16(), Vector128.WidenUpper(corner).AsInt16());
        return Vector128.Narrow(lower.AsUInt16(), upper.AsUInt16());
    }
}
