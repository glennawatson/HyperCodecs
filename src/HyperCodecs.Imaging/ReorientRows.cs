// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Copies four-byte pixels from a source to a destination along precomputed steps.</summary>
internal static class ReorientRows
{
    /// <summary>The pixels in a 128-bit vector, and the side of the blocks a turned copy transposes.</summary>
    private const int Block = 4;

    /// <summary>The destination rows in a tile of a turned copy: the pixels in a 64-byte cache line of a source row.</summary>
    private const int TileRows = 16;

    /// <summary>The destination columns in a tile of a turned copy, one source row each, so a tile's source lines fit in the first-level cache.</summary>
    private const int TileColumns = 64;

    /// <summary>Copies every destination pixel from its source position with the fastest vectors available.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="layout">The destination dimensions and row pitch.</param>
    /// <param name="steps">Where each destination pixel comes from.</param>
    /// <param name="cancellationToken">Cancels between rows or strips of rows.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Copy(ReadOnlySpan<uint> source, Span<uint> destination, ImageBufferLayout layout, ReorientSteps steps, CancellationToken cancellationToken) =>
        Copy(source, destination, layout, steps, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated, cancellationToken);

    /// <summary>Copies every destination pixel from its source position with the chosen vector widths, so tests can reach each path.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="layout">The destination dimensions and row pitch.</param>
    /// <param name="steps">Where each destination pixel comes from.</param>
    /// <param name="wide">Whether to use 256-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    /// <param name="narrow">Whether to use 128-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    /// <param name="cancellationToken">Cancels between rows or strips of rows.</param>
    internal static void Copy(ReadOnlySpan<uint> source, Span<uint> destination, ImageBufferLayout layout, ReorientSteps steps, bool wide, bool narrow, CancellationToken cancellationToken)
    {
        if (!steps.FollowsRows)
        {
            CopyTurned(source, destination, layout, steps, narrow, cancellationToken);
            return;
        }

        var width = layout.Size.Width;
        var rowPixels = layout.Stride / FramePixel.Bytes;
        for (var row = 0; row < layout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = destination.Slice(row * rowPixels, width);
            var first = (int)(steps.Start + (row * steps.Down));
            if (steps.Across > 0)
            {
                source.Slice(first, width).CopyTo(target);
            }
            else
            {
                CopyReversed(source.Slice(first - width + 1, width), target, wide, narrow);
            }
        }
    }

    /// <summary>Writes a row of pixels in reverse order.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="target">The destination pixels, the same length.</param>
    /// <param name="wide">Whether to use 256-bit vectors.</param>
    /// <param name="narrow">Whether to use 128-bit vectors.</param>
    private static void CopyReversed(ReadOnlySpan<uint> source, Span<uint> target, bool wide, bool narrow)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(target);
        var index = 0;
        var length = source.Length;
        if (wide)
        {
            var reverse = Vector256.Create(0x7U, 0x6, 0x5, 0x4, 0x3, 0x2, 0x1, 0x0);
            for (; index <= length - Vector256<uint>.Count; index += Vector256<uint>.Count)
            {
                Vector256.Shuffle(Vector256.LoadUnsafe(ref from, (nuint)(length - index - Vector256<uint>.Count)), reverse).StoreUnsafe(ref to, (nuint)index);
            }
        }

        if (narrow)
        {
            var reverse = Vector128.Create(0x3U, 0x2, 0x1, 0x0);
            for (; index <= length - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                Vector128.Shuffle(Vector128.LoadUnsafe(ref from, (nuint)(length - index - Vector128<uint>.Count)), reverse).StoreUnsafe(ref to, (nuint)index);
            }
        }

        for (; index < length; index++)
        {
            target[index] = source[length - 1 - index];
        }
    }

    /// <summary>Copies destination rows that run down source columns, four rows at a time, transposing 4 by 4 blocks.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="layout">The destination dimensions and row pitch.</param>
    /// <param name="steps">Where each destination pixel comes from: across is a whole source row, down is one pixel either way.</param>
    /// <param name="narrow">Whether to use 128-bit vectors.</param>
    /// <param name="cancellationToken">Cancels between strips of rows.</param>
    private static void CopyTurned(ReadOnlySpan<uint> source, Span<uint> destination, ImageBufferLayout layout, ReorientSteps steps, bool narrow, CancellationToken cancellationToken)
    {
        var height = layout.Size.Height;
        var row = 0;
        if (narrow)
        {
            var blockWidth = layout.Size.Width - (layout.Size.Width % Block);
            for (; row <= height - TileRows; row += TileRows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CopyTurnedTile(source, destination, layout, steps, new(row, TileRows), blockWidth);
            }

            for (; row <= height - Block; row += Block)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CopyTurnedTile(source, destination, layout, steps, new(row, Block), blockWidth);
            }
        }

        for (; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CopyGathered(source, destination, layout, steps, row, 0);
        }
    }

    /// <summary>
    /// Copies a band of destination rows, a multiple of four, in tiles of columns, then the columns past the whole blocks one pixel at a time.
    /// Sixteen rows read a whole 64-byte line from each source row, so each tile finishes its source lines while they are in cache.
    /// </summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="layout">The destination dimensions and row pitch.</param>
    /// <param name="steps">Where each destination pixel comes from.</param>
    /// <param name="band">The destination rows, as a first row and a count.</param>
    /// <param name="blockWidth">The columns covered by whole blocks.</param>
    private static void CopyTurnedTile(ReadOnlySpan<uint> source, Span<uint> destination, ImageBufferLayout layout, ReorientSteps steps, RowBand band, int blockWidth)
    {
        var (top, rows) = band;
        for (var left = 0; left < blockWidth; left += TileColumns)
        {
            var columns = new ColumnRange(left, Math.Min(blockWidth, left + TileColumns));
            for (var strip = top; strip < top + rows; strip += Block)
            {
                CopyTurnedBlocks(source, destination, layout, steps, strip, columns);
            }
        }

        for (var line = top; line < top + rows; line++)
        {
            CopyGathered(source, destination, layout, steps, line, blockWidth);
        }
    }

    /// <summary>Copies a run of whole 4 by 4 blocks in four destination rows by transposing them.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="layout">The destination dimensions and row pitch.</param>
    /// <param name="steps">Where each destination pixel comes from.</param>
    /// <param name="row">The strip's first destination row.</param>
    /// <param name="columns">The destination columns, whole blocks only.</param>
    private static void CopyTurnedBlocks(ReadOnlySpan<uint> source, Span<uint> destination, ImageBufferLayout layout, ReorientSteps steps, int row, ColumnRange columns)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var rowPixels = (nuint)(layout.Stride / FramePixel.Bytes);
        var backwards = steps.Down < 0;

        // A backwards run of four ends at its first pixel, so it loads from three pixels earlier and is mirrored.
        var stripStart = steps.Start + (row * steps.Down) - (backwards ? Block - 1 : 0);
        var stripOrigin = (nuint)row * rowPixels;
        for (var column = columns.Left; column < columns.Right; column += Block)
        {
            var block = PixelBlock.Load(ref from, stripStart + (column * steps.Across), steps.Across);
            (backwards ? block.Mirrored : block).Transposed.Store(ref to, stripOrigin + (nuint)column, rowPixels);
        }
    }

    /// <summary>Copies the pixels of one destination row from a column onwards, one at a time.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="layout">The destination dimensions and row pitch.</param>
    /// <param name="steps">Where each destination pixel comes from.</param>
    /// <param name="row">The destination row.</param>
    /// <param name="firstColumn">The first destination column to copy.</param>
    private static void CopyGathered(ReadOnlySpan<uint> source, Span<uint> destination, ImageBufferLayout layout, ReorientSteps steps, int row, int firstColumn)
    {
        var target = destination.Slice(row * (layout.Stride / FramePixel.Bytes), layout.Size.Width);
        var from = steps.Start + (row * steps.Down);
        for (var column = firstColumn; column < target.Length; column++)
        {
            target[column] = source[(int)(from + (column * steps.Across))];
        }
    }
}
