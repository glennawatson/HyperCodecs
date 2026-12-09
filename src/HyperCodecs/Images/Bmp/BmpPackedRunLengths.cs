// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Bmp;

/// <summary>Draws BI_RLE4 and BI_RLE8 into native index rows.</summary>
internal static class BmpPackedRunLengths
{
    /// <summary>Expands runs directly into packed indices, leaving skipped pixels at index zero.</summary>
    /// <param name="source">The compressed pixel payload.</param>
    /// <param name="destination">The top-down packed raster.</param>
    /// <param name="layout">The validated bitmap format.</param>
    /// <param name="stride">The packed output row width in bytes.</param>
    /// <param name="cancellationToken">Cancels run decoding.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, in BmpLayout layout, int stride, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        destination.Clear();
        var packed = layout.Header.BitsPerPixel == BmpHeader.NibbleDepth;
        var reader = new BmpRunLengthReader(source, layout.Header.Size, packed);
        while (reader.TryRead(out var run, cancellationToken))
        {
            var row = destination.Slice(run.Row * stride, stride);
            if (packed)
            {
                WriteNibbles(row, in run, layout.PaletteCount);
            }
            else
            {
                WriteBytes(row.Slice(run.Column, run.Count), in run, layout.PaletteCount);
            }
        }
    }

    /// <summary>Writes one RLE8 run without looking up colors.</summary>
    /// <param name="target">The exact bytes covered by the run.</param>
    /// <param name="run">The validated run-length command.</param>
    /// <param name="entries">The number of palette entries.</param>
    private static void WriteBytes(Span<byte> target, scoped in BmpRunLengthRun run, int entries)
    {
        if (run.Literal.IsEmpty)
        {
            CheckIndex(run.Pattern, entries);
            target.Fill(run.Pattern);
            return;
        }

        if (entries < BmpPalette.MaximumEntries)
        {
            BmpPackedRows.ValidateIndices(run.Literal, run.Count, BmpHeader.IndexDepth, entries);
        }

        run.Literal.CopyTo(target);
    }

    /// <summary>Writes an RLE4 run, preserving nibbles outside its bounds.</summary>
    /// <param name="row">The destination scanline.</param>
    /// <param name="run">The validated run-length command.</param>
    /// <param name="entries">The number of palette entries.</param>
    private static void WriteNibbles(Span<byte> row, scoped in BmpRunLengthRun run, int entries)
    {
        var target = row[(run.Column / BmpRows.NibblesPerByte)..];
        var odd = (run.Column & 1) != 0;
        if (!run.Literal.IsEmpty)
        {
            if (entries <= BmpRows.NibbleMask)
            {
                BmpPackedRows.ValidateIndices(run.Literal, run.Count, BmpHeader.NibbleDepth, entries);
            }

            CopyLiteralNibbles(run.Literal, target, run.Count, odd);
            return;
        }

        var first = BmpRows.Nibble(run.Pattern, 0);
        var next = BmpRows.Nibble(run.Pattern, 1);
        CheckIndex(first, entries);
        if (run.Count > 1)
        {
            CheckIndex(next, entries);
        }

        var count = run.Count;
        var pattern = run.Pattern;
        if (odd)
        {
            target[0] = (byte)((target[0] & ~BmpRows.NibbleMask) | first);
            target = target[1..];
            count--;
            pattern = (byte)((next << BmpHeader.NibbleDepth) | first);
        }

        var pairs = count / BmpRows.NibblesPerByte;
        target[..pairs].Fill(pattern);
        if ((count & 1) != 0)
        {
            target[pairs] = (byte)((pattern & ~BmpRows.NibbleMask) | (target[pairs] & BmpRows.NibbleMask));
        }
    }

    /// <summary>Transfers packed literal indices, shifting the bytes only when the run starts at an odd column.</summary>
    /// <param name="source">The literal indices, high nibble first.</param>
    /// <param name="destination">The output starting at the byte containing the first sample.</param>
    /// <param name="count">The exact number of source indices.</param>
    /// <param name="odd">Whether the output starts at the low nibble of a byte.</param>
    private static void CopyLiteralNibbles(ReadOnlySpan<byte> source, Span<byte> destination, int count, bool odd)
    {
        var pairs = count / BmpRows.NibblesPerByte;
        if (!odd)
        {
            source[..pairs].CopyTo(destination);
            if ((count & 1) != 0)
            {
                destination[pairs] = (byte)((source[pairs] & ~BmpRows.NibbleMask) | (destination[pairs] & BmpRows.NibbleMask));
            }

            return;
        }

        destination[0] = (byte)((destination[0] & ~BmpRows.NibbleMask) | BmpRows.Nibble(source[0], 0));
        var complete = (count - 1) / BmpRows.NibblesPerByte;
        MergeShiftedNibbles(source[..(complete + 1)], destination.Slice(1, complete));

        if ((count & 1) == 0)
        {
            destination[pairs] = (byte)((source[pairs - 1] << BmpHeader.NibbleDepth) | (destination[pairs] & BmpRows.NibbleMask));
        }
    }

    /// <summary>Merges the low nibble of each byte with the high nibble of its neighbour.</summary>
    /// <param name="source">The source bytes, including one lookahead byte.</param>
    /// <param name="destination">The output bytes that contain two complete samples.</param>
    private static void MergeShiftedNibbles(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var lastVector = destination.Length - Vector<byte>.Count;
        if (Vector.IsHardwareAccelerated && lastVector >= 0)
        {
            ref var input = ref MemoryMarshal.GetReference(source);
            ref var output = ref MemoryMarshal.GetReference(destination);
            for (var index = 0; index < lastVector; index += Vector<byte>.Count)
            {
                MergeVector(ref input, ref output, (nuint)index);
            }

            // Rewriting a few identical output bytes avoids a scalar tail. The source has one lookahead byte.
            MergeVector(ref input, ref output, (nuint)lastVector);
            return;
        }

        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = (byte)((source[index] << BmpHeader.NibbleDepth) | BmpRows.Nibble(source[index + 1], 0));
        }
    }

    /// <summary>Combines one vector of nibble pairs within a previously bounded span.</summary>
    /// <param name="source">The start of the source bytes including the lookahead byte.</param>
    /// <param name="destination">The start of the output bytes.</param>
    /// <param name="offset">The offset of the first pair to merge.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void MergeVector(ref byte source, ref byte destination, nuint offset)
    {
        var current = Vector.AsVectorUInt16(Vector.LoadUnsafe(ref source, offset));
        var next = Vector.AsVectorUInt16(Vector.LoadUnsafe(ref source, offset + 1));

        // Word shifts move bits between bytes, so mask each result down to its own nibble.
        var high = Vector.AsVectorByte(current << BmpHeader.NibbleDepth) & new Vector<byte>(0xF0);
        var low = Vector.AsVectorByte(next >> BmpHeader.NibbleDepth) & new Vector<byte>(BmpRows.NibbleMask);
        (high | low).StoreUnsafe(ref destination, offset);
    }

    /// <summary>Validates a palette index without expanding its color.</summary>
    /// <param name="index">The referenced index.</param>
    /// <param name="entries">The palette size.</param>
    /// <exception cref="InvalidDataException">The index does not exist in the palette.</exception>
    private static void CheckIndex(int index, int entries)
    {
        if (index >= entries)
        {
            throw BmpPalette.MissingEntry();
        }
    }
}
