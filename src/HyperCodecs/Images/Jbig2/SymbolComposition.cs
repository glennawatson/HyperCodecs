// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Composes symbol bitmaps into a packed region, clipping at all four edges.</summary>
internal static class SymbolComposition
{
    /// <summary>The maximum number of pixels composed between cancellation checks.</summary>
    private const int PixelsPerChunk = 4096;

    /// <summary>Draws the part of a symbol inside the destination.</summary>
    /// <param name="symbol">The symbol bitmap.</param>
    /// <param name="placement">The unclipped top-left position and combination operator.</param>
    /// <param name="canvas">The destination dimensions.</param>
    /// <param name="destination">The packed text region.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Draw(SymbolBitmap symbol, SymbolPlacement placement, ImageSize canvas, Span<byte> destination, CancellationToken cancellationToken) =>
        Draw(symbol.Pixels, symbol.Size, placement, canvas, destination, cancellationToken);

    /// <summary>Draws a packed glyph from a dictionary arena into an existing canvas.</summary>
    /// <param name="pixels">The packed black-one glyph.</param>
    /// <param name="size">The visible dimensions of the glyph.</param>
    /// <param name="placement">The unclipped top-left position and combination operator.</param>
    /// <param name="canvas">The destination dimensions.</param>
    /// <param name="destination">The packed text region.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    internal static void Draw(ReadOnlySpan<byte> pixels, ImageSize size, SymbolPlacement placement, ImageSize canvas, Span<byte> destination, CancellationToken cancellationToken)
    {
        var left = Math.Max(0, placement.X);
        var top = Math.Max(0, placement.Y);
        var right = Math.Min(canvas.Width, placement.X + size.Width);
        var bottom = Math.Min(canvas.Height, placement.Y + size.Height);
        if (left >= right || top >= bottom)
        {
            return;
        }

        var stride = BilevelBitmap.GetStride(canvas.Width);
        var sourceStride = BilevelBitmap.GetStride(size.Width);
        for (var row = (int)top; row < bottom; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourceRow = pixels.Slice((int)(row - placement.Y) * sourceStride, sourceStride);
            var targetRow = destination.Slice(row * stride, stride);
            DrawRow(sourceRow, targetRow, placement, (int)left, (int)right, cancellationToken);
        }
    }

    /// <summary>Applies the symbol operator to a clipped packed row.</summary>
    /// <param name="source">The symbol row.</param>
    /// <param name="destination">The canvas row.</param>
    /// <param name="placement">The original symbol position and operator.</param>
    /// <param name="left">The first visible column.</param>
    /// <param name="right">The first column after the visible span.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    private static void DrawRow(
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        SymbolPlacement placement,
        int left,
        int right,
        CancellationToken cancellationToken)
    {
        var column = left;
        while (column < right)
        {
            var width = Math.Min(right - column, PixelsPerChunk);
            PackedRegionRows.Combine(source, destination, (int)(column - placement.X), column, width, placement.Operation);
            column += width;
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
