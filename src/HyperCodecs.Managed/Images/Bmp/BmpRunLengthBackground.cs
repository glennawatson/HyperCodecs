// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes palette entry zero only where a BMP run-length stream leaves gaps.</summary>
internal static class BmpRunLengthBackground
{
    /// <summary>Fills the missing pixels between two positions in bottom-up stream order.</summary>
    /// <param name="output">The top-down RGB24 raster.</param>
    /// <param name="size">The validated bitmap dimensions.</param>
    /// <param name="from">The first missing pixel offset in bottom-up order.</param>
    /// <param name="until">The exclusive end offset, possibly one past the last row.</param>
    /// <param name="color">The palette entry for skipped pixels.</param>
    internal static void Fill(Span<byte> output, ImageSize size, int from, int until, uint color)
    {
        const int PixelBytes = PackedRedGreenBlueSamples.PixelBytes;
        var rowBytes = size.Width * PixelBytes;
        var firstRow = from / size.Width;
        var lastRow = until / size.Width;
        var firstColumn = from % size.Width;
        var firstStart = (size.Height - 1 - firstRow) * rowBytes;
        if (firstRow == lastRow)
        {
            BmpRedGreenBlueRows.Fill(output.Slice(firstStart + (firstColumn * PixelBytes), (until - from) * PixelBytes), color, color);
            return;
        }

        var firstColumnBytes = firstColumn * PixelBytes;
        BmpRedGreenBlueRows.Fill(output.Slice(firstStart + firstColumnBytes, rowBytes - firstColumnBytes), color, color);

        // Whole skipped rows are contiguous in the destination even though the stream visits them in reverse.
        var fullBytes = (lastRow - firstRow - 1) * rowBytes;
        if (fullBytes != 0)
        {
            BmpRedGreenBlueRows.Fill(output.Slice(firstStart - fullBytes, fullBytes), color, color);
        }

        var lastColumn = until % size.Width;
        if (lastColumn == 0)
        {
            return;
        }

        BmpRedGreenBlueRows.Fill(output.Slice((size.Height - 1 - lastRow) * rowBytes, lastColumn * PixelBytes), color, color);
    }
}
