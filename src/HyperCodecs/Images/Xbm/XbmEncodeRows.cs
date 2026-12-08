// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Xbm;

/// <summary>Writes the raster without buffering more than one initializer line.</summary>
internal static class XbmEncodeRows
{
    /// <summary>Writes packed XBM scanlines without staging or changing the source.</summary>
    /// <param name="bits">The byte-aligned source rows, low bit first.</param>
    /// <param name="stride">The number of bytes per row.</param>
    /// <param name="tailMask">The visible bits in the last byte of a row.</param>
    /// <param name="destination">Receives the ASCII initializer lines.</param>
    /// <param name="cancellationToken">Cancels between initializer lines.</param>
    internal static void WritePacked(ReadOnlySpan<byte> bits, int stride, byte tailMask, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!bits.IsEmpty)
        {
            var row = bits[..stride];
            while (row.Length > XbmText.LiteralsPerLine)
            {
                cancellationToken.ThrowIfCancellationRequested();
                XbmText.WriteLine(destination, row[..XbmText.LiteralsPerLine], byte.MaxValue);
                row = row[XbmText.LiteralsPerLine..];
            }

            cancellationToken.ThrowIfCancellationRequested();
            XbmText.WriteLine(destination, row, tailMask);
            bits = bits[stride..];
        }
    }

    /// <summary>Thresholds and packs RGBA scanlines before writing them as XBM literals.</summary>
    /// <param name="pixels">The packed RGBA8 source rows.</param>
    /// <param name="stride">The number of bytes per RGBA8 row.</param>
    /// <param name="destination">Receives the ASCII initializer lines.</param>
    /// <param name="cancellationToken">Cancels between initializer lines.</param>
    internal static void WriteRedGreenBlueAlpha(ReadOnlySpan<byte> pixels, int stride, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        const int RedGreenBlueAlphaBytesPerLiteral = ImageSize.PixelBytes * XbmPack.ByteBits;
        const int RedGreenBlueAlphaBytesPerLine = XbmText.LiteralsPerLine * RedGreenBlueAlphaBytesPerLiteral;
        Span<byte> packed = stackalloc byte[XbmText.LiteralsPerLine];
        while (!pixels.IsEmpty)
        {
            var row = pixels[..stride];
            while (!row.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var consumed = Math.Min(row.Length, RedGreenBlueAlphaBytesPerLine);
                var literalCount = ((consumed - 1) / RedGreenBlueAlphaBytesPerLiteral) + 1;
                var line = packed[..literalCount];
                XbmPack.FromRedGreenBlueAlpha(row[..consumed], line);
                XbmText.WriteLine(destination, line, byte.MaxValue);
                row = row[consumed..];
            }

            pixels = pixels[stride..];
        }
    }
}
