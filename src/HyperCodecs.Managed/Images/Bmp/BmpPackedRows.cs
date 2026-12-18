// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Bmp;

/// <summary>Copies double word-aligned index rows without expanding the colour table.</summary>
internal static class BmpPackedRows
{
    /// <summary>Copies indexed rows in display order, excluding stored row padding.</summary>
    /// <param name="source">The bounded BMP pixel payload.</param>
    /// <param name="destination">The contiguous packed rows.</param>
    /// <param name="layout">The validated source row sizes and palette count.</param>
    /// <param name="stride">The packed output row width in bytes.</param>
    /// <param name="invert">Whether to normalize a reversed black-and-white palette.</param>
    /// <param name="cancellationToken">Cancels row copying.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, in BmpLayout layout, int stride, bool invert, CancellationToken cancellationToken)
    {
        var header = layout.Header;
        var depth = header.BitsPerPixel;
        var width = header.Size.Width;
        var used = (width % (BmpHeader.IndexDepth / depth)) * depth;
        var lastByteMask = used == 0 ? byte.MaxValue : (byte)(byte.MaxValue << (BmpHeader.IndexDepth - used));
        var incompletePalette = layout.PaletteCount < (1 << depth);
        for (var y = 0; y < header.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = source.Slice(y * layout.RowStride, stride);
            var row = header.TopDown ? y : header.Size.Height - 1 - y;
            var output = destination.Slice(row * stride, stride);
            if (incompletePalette)
            {
                ValidateIndices(input, width, depth, layout.PaletteCount);
            }

            if (invert)
            {
                PackedByteRows.CopyInverted(input, output, cancellationToken);
            }
            else
            {
                input.CopyTo(output);
            }

            output[^1] &= lastByteMask;
        }
    }

    /// <summary>Checks the visible samples of a row or absolute run-length command against a short palette.</summary>
    /// <param name="indices">The packed source bytes, including any partial byte.</param>
    /// <param name="width">The number of indices, excluding unused bits.</param>
    /// <param name="depth">The bits per index.</param>
    /// <param name="entries">The number of valid palette entries.</param>
    /// <exception cref="InvalidDataException">A visible index refers to a missing palette entry.</exception>
    internal static void ValidateIndices(ReadOnlySpan<byte> indices, int width, int depth, int entries)
    {
        var missing = depth switch
        {
            BmpHeader.IndexDepth => indices.ContainsAnyInRange((byte)entries, byte.MaxValue),
            BmpHeader.NibbleDepth => HasMissingNibble(indices, width, entries),
            _ => HasSetBit(indices, width),
        };
        if (missing)
        {
            throw BmpPalette.MissingEntry();
        }
    }

    /// <summary>Checks a one-bit row with only a zero palette entry.</summary>
    /// <param name="indices">The packed index bytes.</param>
    /// <param name="width">The number of visible bits.</param>
    /// <returns>Whether an index refers to entry one.</returns>
    private static bool HasSetBit(ReadOnlySpan<byte> indices, int width)
    {
        var used = width % BmpHeader.IndexDepth;
        return indices[..(width / BmpHeader.IndexDepth)].ContainsAnyExcept((byte)0)
            || (used != 0 && (indices[^1] >> (BmpHeader.IndexDepth - used)) != 0);
    }

    /// <summary>Checks both nibbles of complete bytes and only the high nibble of a partial byte.</summary>
    /// <param name="indices">The packed index bytes.</param>
    /// <param name="width">The number of visible samples.</param>
    /// <param name="entries">The number of valid palette entries.</param>
    /// <returns>Whether a nibble refers past the table.</returns>
    private static bool HasMissingNibble(ReadOnlySpan<byte> indices, int width, int entries)
    {
        foreach (var value in indices[..(width / BmpRows.NibblesPerByte)])
        {
            if (BmpRows.Nibble(value, 0) >= entries || BmpRows.Nibble(value, 1) >= entries)
            {
                return true;
            }
        }

        return (width & 1) != 0 && BmpRows.Nibble(indices[^1], 0) >= entries;
    }
}
