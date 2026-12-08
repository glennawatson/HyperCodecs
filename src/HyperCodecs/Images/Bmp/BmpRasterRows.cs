// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes Windows bitmap rows in display order without a second raster.</summary>
internal static class BmpRasterRows
{
    /// <summary>Decodes the visible pixels while excluding the DIB alignment bytes.</summary>
    /// <param name="pixels">The validated pixel array.</param>
    /// <param name="output">The caller's exact packed raster.</param>
    /// <param name="layout">The source row layout and channel masks.</param>
    /// <param name="format">The output channel order.</param>
    /// <param name="rowBytes">The number of output bytes in one row.</param>
    /// <param name="palette">The checked opaque colours for indexed data.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Decode(
        ReadOnlySpan<byte> pixels,
        Span<byte> output,
        in BmpLayout layout,
        BmpRasterFormat format,
        int rowBytes,
        ReadOnlySpan<uint> palette,
        CancellationToken cancellationToken)
    {
        var header = layout.Header;
        var vectors = BmpPaletteVectors.Create(palette);
        for (var y = 0; y < header.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var targetRow = header.TopDown ? y : header.Size.Height - 1 - y;
            var source = pixels.Slice(y * layout.RowStride, layout.RowStride);
            var target = output.Slice(targetRow * rowBytes, rowBytes);
            if (format == BmpRasterFormat.BlueGreenRedAlpha32)
            {
                BmpMaskedRasterRows.WriteBlueGreenRedAlpha(source, target, layout.Masks, header.BitsPerPixel);
            }
            else
            {
                WriteRedGreenBlue(source, target, in layout, palette, in vectors);
            }
        }
    }

    /// <summary>Dispatches an opaque row using the bitmap's original bit depth.</summary>
    /// <param name="source">The stored row with padding.</param>
    /// <param name="output">The packed RGB24 row.</param>
    /// <param name="layout">The source layout.</param>
    /// <param name="palette">The indexed bitmap's colour table.</param>
    /// <param name="vectors">The byte-shuffle lookup tables.</param>
    private static void WriteRedGreenBlue(ReadOnlySpan<byte> source, Span<byte> output, in BmpLayout layout, ReadOnlySpan<uint> palette, in BmpPaletteVectors vectors)
    {
        var header = layout.Header;
        switch (header.BitsPerPixel)
        {
            case BmpHeader.BlueGreenRedDepth:
            {
                BmpRedGreenBlueRows.WriteBlueGreenRed(source, output);
                break;
            }

            case BmpHeader.DoubleWordDepth when header.Compression == BmpCompression.RedGreenBlue:
            {
                PackedRedGreenBlueSamples.Copy(source, output, blueGreenRed: true, BmpBlueGreenRedRows.IsShuffleAccelerated);
                break;
            }

            case BmpHeader.WordDepth or BmpHeader.DoubleWordDepth:
            {
                BmpMaskedRasterRows.WriteRedGreenBlue(source, output, layout.Masks, header.BitsPerPixel);
                break;
            }

            default:
            {
                BmpRedGreenBlueRows.WriteIndexed(source, output, header.BitsPerPixel, palette, in vectors);
                break;
            }
        }
    }
}
