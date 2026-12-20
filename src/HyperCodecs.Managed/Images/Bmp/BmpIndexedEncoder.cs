// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes uncompressed, palette-indexed Windows bitmaps.</summary>
internal static class BmpIndexedEncoder
{
    /// <summary>Writes a bottom-up bitmap with packed palette indices.</summary>
    /// <param name="indices">One palette index per pixel in top-down row order.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="paletteRedGreenBlue">The packed RGB palette.</param>
    /// <param name="bitsPerPixel">The bits per palette index.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index depth is not 1, 4, or 8.</exception>
    internal static void Encode(
        ReadOnlySpan<byte> indices,
        ImageSize size,
        ReadOnlySpan<byte> paletteRedGreenBlue,
        int bitsPerPixel,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        if (bitsPerPixel is not (BmpHeader.MonochromeDepth or BmpHeader.NibbleDepth or BmpHeader.IndexDepth))
        {
            throw new ArgumentOutOfRangeException(nameof(bitsPerPixel), bitsPerPixel, "BMP index depth must be 1, 4, or 8 bits.");
        }

        var maximumIndex = BmpIndexRows.Validate(indices, size, paletteRedGreenBlue, bitsPerPixel);
        BmpIndexRows.ValidateColours(indices, maximumIndex, cancellationToken);
        var rowBytes = BmpIndexRows.PackedLength(size.Width, bitsPerPixel);
        var stride = BmpOutputRows.Align(rowBytes);
        var header = new BmpHeader(size, BmpHeader.InformationLength, bitsPerPixel, BmpCompression.RedGreenBlue, TopDown: false);
        cancellationToken.ThrowIfCancellationRequested();
        BmpOutputHeader.Write(destination, header, (uint)stride * (uint)size.Height, paletteRedGreenBlue, []);
        for (var offset = indices.Length - size.Width; offset >= 0; offset -= size.Width)
        {
            BmpIndexRows.Write(indices.Slice(offset, size.Width), bitsPerPixel, destination, cancellationToken);
            BmpOutputRows.WritePadding(destination, stride - rowBytes);
        }
    }
}
