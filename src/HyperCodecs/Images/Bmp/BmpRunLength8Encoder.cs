// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes opaque, palette-indexed Windows bitmaps with BI_RLE8 compression.</summary>
internal static class BmpRunLength8Encoder
{
    /// <summary>The number of RGB bytes per input palette entry.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>The file offset of bfOffBits.</summary>
    private const int FileOffsetField = 10;

    /// <summary>The DIB offset of biHeight.</summary>
    private const int HeightField = 8;

    /// <summary>The DIB offset of biPlanes.</summary>
    private const int PlanesField = 12;

    /// <summary>The DIB offset of biBitCount.</summary>
    private const int DepthField = 14;

    /// <summary>The DIB offset of biCompression.</summary>
    private const int CompressionField = 16;

    /// <summary>The DIB offset of biSizeImage.</summary>
    private const int ImageLengthField = 20;

    /// <summary>The DIB offset of biClrUsed.</summary>
    private const int ColoursUsedField = 32;

    /// <summary>Appends a bottom-up RLE8 bitmap after checking all source indices.</summary>
    /// <param name="indices">The exact top-down raster, one byte per pixel.</param>
    /// <param name="size">The raster dimensions in pixels.</param>
    /// <param name="paletteRedGreenBlue">One to 256 consecutive, opaque RGB8 palette entries.</param>
    /// <param name="destination">The writer that receives the bitmap.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The input length does not match the raster or palette format.</exception>
    /// <exception cref="ArgumentException">A pixel references a missing palette entry.</exception>
    internal static void Encode(ReadOnlySpan<byte> indices, ImageSize size, ReadOnlySpan<byte> paletteRedGreenBlue, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(indices.Length, size.RedGreenBlueAlphaByteCount / ImageSize.PixelBytes, nameof(indices));
        ArgumentOutOfRangeException.ThrowIfZero(paletteRedGreenBlue.Length, nameof(paletteRedGreenBlue));
        ArgumentOutOfRangeException.ThrowIfNotEqual(paletteRedGreenBlue.Length % RedGreenBlueBytes, 0, nameof(paletteRedGreenBlue));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(paletteRedGreenBlue.Length, BmpPalette.MaximumEntries * RedGreenBlueBytes, nameof(paletteRedGreenBlue));
        cancellationToken.ThrowIfCancellationRequested();
        var dataLength = Measure(indices, size, paletteRedGreenBlue.Length / RedGreenBlueBytes, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        WriteHeaders(destination, size, dataLength, paletteRedGreenBlue);
        WriteRows(destination, indices, size, cancellationToken);
    }

    /// <summary>Checks the palette indices and counts command bytes before writing the header.</summary>
    /// <param name="indices">The validated index raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="colours">The number of palette entries.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The exact length of the compressed pixel array.</returns>
    /// <exception cref="ArgumentException">A pixel references a missing palette entry.</exception>
    private static uint Measure(ReadOnlySpan<byte> indices, ImageSize size, int colours, CancellationToken cancellationToken)
    {
        var length = (uint)(sizeof(ushort) * (size.Height + 1));
        var maximumIndex = (byte)(colours - 1);
        for (var offset = 0; offset < indices.Length; offset += size.Width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = indices.Slice(offset, size.Width);
            if (maximumIndex != byte.MaxValue && row.ContainsAnyExceptInRange((byte)0, maximumIndex))
            {
                throw new ArgumentException("A BMP palette index has no matching colour.", nameof(indices));
            }

            length += (uint)BmpRunLength8Packets.RunRow(row, destination: null, cancellationToken);
        }

        return length;
    }

    /// <summary>Writes the file header, information header and RGBQUAD palette.</summary>
    /// <param name="destination">The writer at the start of the new bitmap.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="dataLength">The exact compressed pixel array length.</param>
    /// <param name="paletteRedGreenBlue">The caller's ordered palette.</param>
    private static void WriteHeaders(IBufferWriter<byte> destination, ImageSize size, uint dataLength, ReadOnlySpan<byte> paletteRedGreenBlue)
    {
        var colours = paletteRedGreenBlue.Length / RedGreenBlueBytes;
        var paletteOffset = BmpFileHeader.Length + BmpHeader.InformationLength;
        var pixelOffset = paletteOffset + (colours * sizeof(uint));
        var headers = destination.GetSpan(pixelOffset)[..pixelOffset];
        headers.Clear();
        "BM"u8.CopyTo(headers);
        BinaryPrimitives.WriteUInt32LittleEndian(headers[sizeof(ushort)..], dataLength + (uint)pixelOffset);
        BinaryPrimitives.WriteInt32LittleEndian(headers[FileOffsetField..], pixelOffset);
        WriteInformation(headers[BmpFileHeader.Length..paletteOffset], size, dataLength, colours);
        WritePalette(paletteRedGreenBlue, headers[paletteOffset..]);
        destination.Advance(pixelOffset);
    }

    /// <summary>Describes the compressed pixels and palette in BITMAPINFOHEADER.</summary>
    /// <param name="header">The cleared information header.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="dataLength">The exact compressed pixel array length.</param>
    /// <param name="colours">The number of palette entries.</param>
    private static void WriteInformation(Span<byte> header, ImageSize size, uint dataLength, int colours)
    {
        // Bitmap Header Types: compressed run-length bitmaps have positive, bottom-up height.
        BinaryPrimitives.WriteInt32LittleEndian(header, BmpHeader.InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(header[sizeof(uint)..], size.Width);
        BinaryPrimitives.WriteInt32LittleEndian(header[HeightField..], size.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(header[PlanesField..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[DepthField..], BmpHeader.IndexDepth);
        BinaryPrimitives.WriteUInt32LittleEndian(header[CompressionField..], (uint)BmpCompression.RunLength8);
        BinaryPrimitives.WriteUInt32LittleEndian(header[ImageLengthField..], dataLength);
        BinaryPrimitives.WriteInt32LittleEndian(header[ColoursUsedField..], colours);
    }

    /// <summary>Writes palette triples in RGBQUAD order with reserved bytes left zero.</summary>
    /// <param name="source">The packed RGB palette.</param>
    /// <param name="destination">The cleared RGBQUAD palette.</param>
    private static void WritePalette(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        for (var offset = 0; offset < destination.Length; offset += sizeof(uint))
        {
            destination[offset] = source[BmpPalette.RedByte];
            destination[offset + 1] = source[1];
            destination[offset + BmpPalette.RedByte] = source[0];
            source = source[RedGreenBlueBytes..];
        }
    }

    /// <summary>Writes the index rows from bottom to top and terminates the bitmap.</summary>
    /// <param name="destination">The writer at the start of the compressed pixel array.</param>
    /// <param name="indices">The top-down index raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void WriteRows(IBufferWriter<byte> destination, ReadOnlySpan<byte> indices, ImageSize size, CancellationToken cancellationToken)
    {
        for (var offset = indices.Length - size.Width; offset >= 0; offset -= size.Width)
        {
            _ = BmpRunLength8Packets.RunRow(indices.Slice(offset, size.Width), destination, cancellationToken);
            BmpRunLength8Packets.WriteEscape(destination, 0);
        }

        cancellationToken.ThrowIfCancellationRequested();
        BmpRunLength8Packets.WriteEscape(destination, 1);
    }
}
