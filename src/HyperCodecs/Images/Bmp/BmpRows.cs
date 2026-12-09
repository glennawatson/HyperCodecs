// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Bmp;

/// <summary>Decodes double word-aligned Windows bitmap scanlines.</summary>
internal static class BmpRows
{
    /// <summary>The number of samples packed into one byte of 4-bit pixels.</summary>
    internal const int NibblesPerByte = 2;

    /// <summary>The bits used by a 4-bit palette index.</summary>
    internal const int NibbleMask = 0xF;

    /// <summary>Writes stored rows in top-down order while ignoring the stored padding bytes.</summary>
    /// <param name="source">The uncompressed BMP pixel bytes.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="layout">The checked source layout.</param>
    /// <param name="palette">The unpacked colours for indexed images.</param>
    /// <param name="cancellationToken">Cancels scanline decoding.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, in BmpLayout layout, ReadOnlySpan<uint> palette, CancellationToken cancellationToken)
    {
        var header = layout.Header;
        var rowBytes = header.Size.Width * ImageSize.PixelBytes;
        for (var y = 0; y < header.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = header.TopDown ? y : header.Size.Height - 1 - y;
            var input = source.Slice(y * layout.RowStride, layout.RowStride);
            var output = destination.Slice(row * rowBytes, rowBytes);
            DecodeRow(input, output, layout, palette);
        }
    }

    /// <summary>Returns the first or second index in a packed byte.</summary>
    /// <param name="packed">Two four-bit indices, high nibble first.</param>
    /// <param name="index">The index position in the run or scanline.</param>
    /// <returns>The palette index.</returns>
    internal static int Nibble(byte packed, int index) => (index & 1) == 0 ? packed >> BmpHeader.NibbleDepth : packed & NibbleMask;

    /// <summary>Reads a source index in most-significant-bit order.</summary>
    /// <param name="source">The packed palette indices for the row.</param>
    /// <param name="depth">The number of bits per index.</param>
    /// <param name="x">The pixel column.</param>
    /// <returns>The decoded palette index.</returns>
    internal static int ReadIndex(ReadOnlySpan<byte> source, int depth, int x) => depth switch
    {
        BmpHeader.IndexDepth => source[x],
        BmpHeader.NibbleDepth => Nibble(source[x / NibblesPerByte], x),
        _ => (source[x / BmpHeader.IndexDepth] >> (BmpHeader.IndexDepth - 1 - (x % BmpHeader.IndexDepth))) & 1,
    };

    /// <summary>Dispatches one uncompressed scanline by its pixel layout.</summary>
    /// <param name="source">The stored row including padding.</param>
    /// <param name="destination">The packed RGBA row.</param>
    /// <param name="layout">The checked source layout.</param>
    /// <param name="palette">The unpacked palette for indexed images.</param>
    private static void DecodeRow(ReadOnlySpan<byte> source, Span<byte> destination, in BmpLayout layout, ReadOnlySpan<uint> palette)
    {
        var header = layout.Header;
        switch (header.BitsPerPixel)
        {
            case BmpHeader.BlueGreenRedDepth:
            {
                BmpBlueGreenRedRows.Decode(source, destination, BmpBlueGreenRedRows.BlueGreenRedBytes, BmpBlueGreenRedRows.IsShuffleAccelerated);
                break;
            }

            case BmpHeader.DoubleWordDepth when header.Compression == BmpCompression.RedGreenBlue:
            {
                BmpBlueGreenRedRows.Decode(source, destination, sizeof(uint), BmpBlueGreenRedRows.IsShuffleAccelerated);
                break;
            }

            case BmpHeader.WordDepth:
            {
                DecodeMasked(source, destination, layout.Masks, sizeof(ushort));
                break;
            }

            case BmpHeader.DoubleWordDepth:
            {
                DecodeMasked(source, destination, layout.Masks, sizeof(uint));
                break;
            }

            default:
            {
                DecodeIndexed(source, destination, header.BitsPerPixel, palette);
                break;
            }
        }
    }

    /// <summary>Extracts the declared or implicit bitfields from each packed sample in a row.</summary>
    /// <param name="source">The stored row including padding.</param>
    /// <param name="destination">The packed RGBA row.</param>
    /// <param name="masks">The validated pixel channel masks.</param>
    /// <param name="stride">The source bytes per pixel.</param>
    private static void DecodeMasked(ReadOnlySpan<byte> source, Span<byte> destination, in BmpMasks masks, int stride)
    {
        var start = 0;
        for (var offset = 0; offset < destination.Length; offset += ImageSize.PixelBytes)
        {
            var sample = stride == sizeof(ushort)
                ? BinaryPrimitives.ReadUInt16LittleEndian(source[start..])
                : BinaryPrimitives.ReadUInt32LittleEndian(source[start..]);
            BinaryPrimitives.WriteUInt32LittleEndian(destination[offset..], masks.Convert(sample));
            start += stride;
        }
    }

    /// <summary>Unpacks indices in most-significant-bit order.</summary>
    /// <param name="source">The stored row including padding.</param>
    /// <param name="destination">The packed RGBA row.</param>
    /// <param name="depth">The number of bits per index.</param>
    /// <param name="palette">The unpacked RGBA palette.</param>
    private static void DecodeIndexed(ReadOnlySpan<byte> source, Span<byte> destination, int depth, ReadOnlySpan<uint> palette)
    {
        var width = destination.Length / ImageSize.PixelBytes;
        for (var x = 0; x < width; x++)
        {
            var index = ReadIndex(source, depth, x);
            BinaryPrimitives.WriteUInt32LittleEndian(destination[(x * ImageSize.PixelBytes)..], BmpPalette.Lookup(palette, index));
        }
    }
}
