// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Projects and clips packed patterns in grid order (T.88 §6.6.5).</summary>
internal static class HalftoneComposition
{
    /// <summary>The mask for periodic cancellation checks inside a grid row.</summary>
    private const int CancellationMask = 0xFFF;

    /// <summary>Marks gray-scale positions whose entire pattern lies outside the region (T.88 §6.6.5.1).</summary>
    /// <param name="grid">The rotated grid of patterns.</param>
    /// <param name="pattern">The pattern dimensions.</param>
    /// <param name="size">The visible region dimensions.</param>
    /// <param name="skip">The destination mask, in the same packed layout as one plane.</param>
    /// <param name="token">Cancels mask generation.</param>
    internal static void WriteSkipMask(in HalftoneGrid grid, ImageSize pattern, ImageSize size, Span<byte> skip, CancellationToken token)
    {
        var stride = BilevelBitmap.GetStride(grid.Size.Width);
        skip.Clear();
        for (var row = 0; row < grid.Size.Height; row++)
        {
            var (x, y) = grid.StartRow(row);
            var output = skip.Slice(row * stride, stride);
            for (var column = 0; column < grid.Size.Width; column++)
            {
                if ((column & CancellationMask) == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                if (!Intersects(x >> HalftoneGrid.FractionalBits, y >> HalftoneGrid.FractionalBits, pattern, size))
                {
                    BilevelBitmap.Set(output, column, 1);
                }

                x += grid.StepX;
                y -= grid.StepY;
            }
        }
    }

    /// <summary>Composes the selected patterns in increasing grid row and column order.</summary>
    /// <param name="grid">The rotated grid of patterns.</param>
    /// <param name="dictionary">The packed collective pattern bitmap.</param>
    /// <param name="target">The initialized halftone region.</param>
    /// <param name="planes">The restored Gray-coded indices and their internal composition operator.</param>
    /// <param name="mode">The permitted recovery for an invalid pattern index.</param>
    /// <param name="token">Cancels composition.</param>
    /// <exception cref="InvalidDataException">A decoded gray-scale value does not have a dictionary pattern.</exception>
    internal static void Draw(in HalftoneGrid grid, in PatternDictionary dictionary, in RegionBitmap target, scoped HalftoneCompositionPlaneSet planes, Jbig2PdfReadMode mode, CancellationToken token)
    {
        var stride = BilevelBitmap.GetStride(grid.Size.Width);
        var size = target.Region.Size;
        var painting = new PaintTarget(target.Pixels, size, planes.Operation);
        var patterns = dictionary.Pixels;
        for (var row = 0; row < grid.Size.Height; row++)
        {
            var (x, y) = grid.StartRow(row);
            var rowOffset = row * stride;
            for (var column = 0; column < grid.Size.Width; column++)
            {
                if ((column & CancellationMask) == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                var pattern = ReadIndex(planes, rowOffset, column);
                if (pattern >= dictionary.Count)
                {
                    pattern = RecoverPattern(dictionary.Count, mode);
                }

                var left = x >> HalftoneGrid.FractionalBits;
                var top = y >> HalftoneGrid.FractionalBits;
                if (Intersects(left, top, dictionary.Size, size))
                {
                    Place(dictionary, patterns, pattern, painting, new((int)left, (int)top));
                }

                x += grid.StepX;
                y -= grid.StepY;
            }
        }
    }

    /// <summary>Selects the last available pattern only when the caller permits compatibility recovery.</summary>
    /// <param name="count">The number of patterns in the dictionary.</param>
    /// <param name="mode">The permitted recovery.</param>
    /// <returns>The last valid pattern index.</returns>
    /// <exception cref="InvalidDataException">Strict decoding does not allow an out-of-range pattern.</exception>
    private static int RecoverPattern(int count, Jbig2PdfReadMode mode) => mode == Jbig2PdfReadMode.Compatible
        ? count - 1
        : throw new InvalidDataException("A JBIG2 halftone value is outside its pattern dictionary.");

    /// <summary>Tests whether a pattern contributes any pixels to the halftone region.</summary>
    /// <param name="left">The signed first column of the pattern.</param>
    /// <param name="top">The signed first row of the pattern.</param>
    /// <param name="pattern">The pattern dimensions.</param>
    /// <param name="size">The region dimensions.</param>
    /// <returns>Whether the pattern and region overlap.</returns>
    private static bool Intersects(long left, long top, ImageSize pattern, ImageSize size) =>
        left < size.Width && left + pattern.Width > 0 && top < size.Height && top + pattern.Height > 0;

    /// <summary>Reads one index from its consecutive binary planes without creating a value array.</summary>
    /// <param name="planes">The packed planes in most-significant-bit order.</param>
    /// <param name="rowOffset">The current row's starting byte in each plane.</param>
    /// <param name="column">The horizontal grid coordinate.</param>
    /// <returns>The unsigned dictionary index.</returns>
    private static int ReadIndex(scoped HalftoneCompositionPlaneSet planes, int rowOffset, int column)
    {
        var data = planes.Pixels;
        if (data.IsEmpty)
        {
            return 0;
        }

        const int ByteBits = PackedRegionRows.BytePixels;
        var shift = ByteBits - 1 - (column & (ByteBits - 1));
        var position = rowOffset + (column / ByteBits);
        var result = 0;
        for (var offset = 0; offset < data.Length; offset += planes.PlaneLength)
        {
            result = (result << 1) | ((data[offset + position] >> shift) & 1);
        }

        return result;
    }

    /// <summary>Places one clipped pattern directly from the collective bitmap.</summary>
    /// <param name="dictionary">The size and row layout of the packed source.</param>
    /// <param name="patterns">The packed collective bitmap.</param>
    /// <param name="pattern">The pattern's dictionary index.</param>
    /// <param name="target">The destination region.</param>
    /// <param name="position">The signed top left position.</param>
    private static void Place(in PatternDictionary dictionary, ReadOnlySpan<byte> patterns, int pattern, scoped PaintTarget target, PatternPosition position)
    {
        var left = Math.Max(0, position.X);
        var top = Math.Max(0, position.Y);
        var right = (int)Math.Min(target.Size.Width, (long)position.X + dictionary.Size.Width);
        var bottom = (int)Math.Min(target.Size.Height, (long)position.Y + dictionary.Size.Height);
        var sourceStart = (pattern * dictionary.Size.Width) + (left - position.X);
        var sourceOffset = (top - position.Y) * dictionary.Stride;
        var targetOffset = top * target.Stride;
        var width = right - left;
        for (var row = top; row < bottom; row++)
        {
            var sourceRow = patterns.Slice(sourceOffset, dictionary.Stride);
            var targetRow = target.Pixels.Slice(targetOffset, target.Stride);
            PackedRegionRows.Combine(sourceRow, targetRow, sourceStart, left, width, target.Operation);
            sourceOffset += dictionary.Stride;
            targetOffset += target.Stride;
        }
    }

    /// <summary>The initialized halftone region and its packed row layout.</summary>
    /// <param name="pixels">The writable region pixels.</param>
    /// <param name="size">The visible region dimensions.</param>
    /// <param name="operation">The operator used to combine a pattern with the region.</param>
    private readonly ref struct PaintTarget(Span<byte> pixels, ImageSize size, byte operation)
    {
        /// <summary>Gets the region's packed pixels.</summary>
        internal Span<byte> Pixels { get; } = pixels;

        /// <summary>Gets the visible region dimensions.</summary>
        internal ImageSize Size { get; } = size;

        /// <summary>Gets the region's packed row stride.</summary>
        internal int Stride { get; } = BilevelBitmap.GetStride(size.Width);

        /// <summary>Gets the pattern composition operator.</summary>
        internal byte Operation { get; } = operation;
    }

    /// <summary>A pattern's top left position known to intersect its region.</summary>
    /// <param name="X">The signed column offset.</param>
    /// <param name="Y">The signed row offset.</param>
    private readonly record struct PatternPosition(int X, int Y);
}
