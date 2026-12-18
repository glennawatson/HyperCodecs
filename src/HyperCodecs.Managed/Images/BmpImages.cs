// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Bmp;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Images;

/// <summary>Reads Windows bitmaps and writes indexed BMP files.</summary>
public static class BmpImages
{
    /// <summary>Reads the dimensions from a BMP file header without decoding the pixels.</summary>
    /// <param name="source">The BMP bytes, starting with the file signature.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions in pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        GetDibSize(BmpFileHeader.Read(source, cancellationToken).Dib(source), cancellationToken);

    /// <summary>Reads the dimensions from a DIB header without decoding the pixels.</summary>
    /// <param name="source">The DIB bytes, starting with the bitmap information header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions in pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetDibSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        BmpHeader.Read(source, cancellationToken).Size;

    /// <summary>Opens a one-, four- or eight-bit indexed BMP without expanding the colour table.</summary>
    /// <param name="source">The BMP bytes, which must remain unchanged while using the returned view.</param>
    /// <param name="cancellationToken">Cancels signature and layout validation.</param>
    /// <returns>The bitmap's palette and packed index decoder.</returns>
    /// <exception cref="NotSupportedException">The bitmap is not indexed or uses an unsupported layout.</exception>
    public static BmpIndexedImage OpenIndexed(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var file = BmpFileHeader.Read(source, cancellationToken);
        return OpenIndexedPixels(file.Dib(source), file.PixelOffset, cancellationToken);
    }

    /// <summary>Opens a packed one-, four- or eight-bit indexed DIB without expanding the colour table.</summary>
    /// <param name="source">The DIB bytes, which must remain unchanged while using the returned view.</param>
    /// <param name="cancellationToken">Cancels header and layout validation.</param>
    /// <returns>The DIB's palette and packed index decoder.</returns>
    /// <exception cref="NotSupportedException">The bitmap is not indexed or uses an unsupported layout.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BmpIndexedImage OpenIndexedDib(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        OpenIndexedPixels(source, 0, cancellationToken);

    /// <summary>Opens a bitmap for packed bilevel, RGB24 or straight BGRA32 output.</summary>
    /// <param name="source">The BMP file, which must remain unchanged while using the view.</param>
    /// <param name="cancellationToken">Cancels header and layout validation.</param>
    /// <returns>The packed raster layout and decoder.</returns>
    /// <exception cref="NotSupportedException">The bitmap wraps a JPEG or PNG stream. Use <see cref="Decode"/> instead.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BmpRaster OpenRaster(ReadOnlySpan<byte> source, CancellationToken cancellationToken) => OpenRaster(source, BmpRasterReadMode.Strict, cancellationToken);

    /// <summary>Opens a packed BMP with explicit handling of file length and missing palette entries.</summary>
    /// <param name="source">The BMP file, which must remain unchanged while using the view.</param>
    /// <param name="mode">The strict or compatible file and palette rules.</param>
    /// <param name="cancellationToken">Cancels header and layout validation.</param>
    /// <returns>The packed raster layout and decoder.</returns>
    public static BmpRaster OpenRaster(ReadOnlySpan<byte> source, BmpRasterReadMode mode, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)BmpRasterReadMode.Compatible);
        var file = BmpFileHeader.Read(source, mode, cancellationToken);
        return OpenRasterPixels(source[..file.FileSize], BmpFileHeader.Length, file.PixelOffset, mode, cancellationToken);
    }

    /// <summary>Opens a DIB for packed bilevel, RGB24 or straight BGRA32 output.</summary>
    /// <param name="source">The DIB without a file header, which must remain unchanged while using the view.</param>
    /// <param name="cancellationToken">Cancels header and layout validation.</param>
    /// <returns>The packed raster layout and decoder.</returns>
    /// <exception cref="NotSupportedException">The DIB wraps a JPEG or PNG stream. Use <see cref="DecodeDib"/> instead.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BmpRaster OpenRasterDib(ReadOnlySpan<byte> source, CancellationToken cancellationToken) => OpenRasterPixels(source, 0, 0, BmpRasterReadMode.Strict, cancellationToken);

    /// <summary>Decodes a BMP file as packed, top-down, straight-alpha RGBA8.</summary>
    /// <param name="source">The BMP bytes, starting with the file signature.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var file = BmpFileHeader.Read(source.Span, cancellationToken);
        return DecodePixels(source[BmpFileHeader.Length..file.FileSize], file.PixelOffset, destination, cancellationToken);
    }

    /// <summary>Decodes a packed DIB as packed, top-down, straight-alpha RGBA8.</summary>
    /// <param name="source">The bitmap information header, optional masks and palette, and pixel data.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize DecodeDib(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken) =>
        DecodePixels(source, 0, destination, cancellationToken);

    /// <summary>Appends a lossless, opaque BMP file using the supplied palette and RLE8 compression.</summary>
    /// <param name="indices">One zero-based palette index per pixel, in top-down row order.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="paletteRedGreenBlue">One to 256 consecutive RGB8 triplets, in palette index order.</param>
    /// <param name="destination">The writer that receives the BMP file.</param>
    /// <param name="cancellationToken">Cancels validation or writing. A cancelled write may leave partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The palette size or index count does not fit the image.</exception>
    /// <exception cref="ArgumentException">A pixel references a missing palette entry.</exception>
    /// <exception cref="InvalidDataException">The image dimensions do not fit in a packed RGBA buffer.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRunLength8(ReadOnlySpan<byte> indices, ImageSize size, ReadOnlySpan<byte> paletteRedGreenBlue, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        BmpRunLength8Encoder.Encode(indices, size, paletteRedGreenBlue, destination, cancellationToken);

    /// <summary>Validates the indexed bitmap header and borrows its palette and payload.</summary>
    /// <param name="source">The DIB bytes including colour table and pixels.</param>
    /// <param name="pixelOffset">The explicit pixel offset, or zero for a packed DIB.</param>
    /// <param name="cancellationToken">Cancels layout validation.</param>
    /// <returns>The checked indexed bitmap.</returns>
    /// <exception cref="NotSupportedException">The DIB does not contain an indexed raster.</exception>
    private static BmpIndexedImage OpenIndexedPixels(ReadOnlySpan<byte> source, int pixelOffset, CancellationToken cancellationToken)
    {
        var header = BmpHeader.Read(source, cancellationToken);
        if (!BmpHeader.IsIndexed(header))
        {
            throw new NotSupportedException("The BMP does not use indexed pixels.");
        }

        return new(source, BmpLayout.Read(source, header, pixelOffset, cancellationToken));
    }

    /// <summary>Validates and borrows a bitmap's display raster.</summary>
    /// <param name="source">The complete bounded BMP file or DIB.</param>
    /// <param name="dibOffset">The position of the DIB header in the source.</param>
    /// <param name="pixelOffset">The explicit pixel offset relative to the DIB, or zero for a packed DIB.</param>
    /// <param name="mode">The palette index handling.</param>
    /// <param name="cancellationToken">Cancels header and layout validation.</param>
    /// <returns>The checked raster.</returns>
    /// <exception cref="NotSupportedException">The bitmap wraps a JPEG or PNG stream.</exception>
    private static BmpRaster OpenRasterPixels(ReadOnlySpan<byte> source, int dibOffset, int pixelOffset, BmpRasterReadMode mode, CancellationToken cancellationToken)
    {
        var dib = source[dibOffset..];
        var header = BmpHeader.Read(dib, cancellationToken);
        if (header.Compression is BmpCompression.Jpeg or BmpCompression.Png)
        {
            throw new NotSupportedException("Use BMP RGBA decoding for embedded JPEG or PNG data.");
        }

        return new(source, dibOffset, BmpLayout.Read(dib, header, pixelOffset, cancellationToken), mode);
    }

    /// <summary>Uses the bitmap layout to dispatch the payload decoder.</summary>
    /// <param name="source">The DIB, excluding any BMP file header.</param>
    /// <param name="pixelOffset">The offset of pixels from the DIB start, or zero for a packed DIB.</param>
    /// <param name="destination">The caller-owned RGBA buffer.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer does not fit the image.</exception>
    private static ImageSize DecodePixels(ReadOnlyMemory<byte> source, int pixelOffset, Span<byte> destination, CancellationToken cancellationToken)
    {
        var header = BmpHeader.Read(source.Span, cancellationToken);
        var byteCount = header.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        var layout = BmpLayout.Read(source.Span, header, pixelOffset, cancellationToken);
        var payload = source.Slice(layout.PixelOffset, layout.PixelLength);
        var output = destination[..byteCount];
        if (header.Compression is BmpCompression.Jpeg or BmpCompression.Png)
        {
            return DecodeEmbedded(payload, output, header, cancellationToken);
        }

        Span<uint> palette = stackalloc uint[BmpPalette.MaximumEntries];
        palette = palette[..layout.PaletteCount];
        BmpPalette.Read(source.Span[layout.PaletteOffset..], palette, header.PaletteStride, cancellationToken);
        if (header.Compression is BmpCompression.RunLength4 or BmpCompression.RunLength8)
        {
            BmpRunLengths.Decode(payload.Span, output, header, palette, cancellationToken);
        }
        else
        {
            BmpRows.Decode(payload.Span, output, layout, palette, cancellationToken);
        }

        return header.Size;
    }

    /// <summary>Checks the embedded stream against the BMP header before decoding it.</summary>
    /// <param name="source">The embedded image bytes.</param>
    /// <param name="destination">The output buffer.</param>
    /// <param name="header">The enclosing bitmap information header.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="InvalidDataException">The embedded image contradicts the enclosing bitmap header.</exception>
    private static ImageSize DecodeEmbedded(ReadOnlyMemory<byte> source, Span<byte> destination, BmpHeader header, CancellationToken cancellationToken)
    {
        var png = header.Compression == BmpCompression.Png;
        var matches = png ? PngImage.Matches(source.Span) : JpegHeader.Matches(source.Span);
        if (!matches)
        {
            throw new InvalidDataException("The embedded BMP image has the wrong signature.");
        }

        var size = png ? PngImage.GetSize(source.Span, cancellationToken) : JpegHeader.Read(source.Span, sizeOnly: true, cancellationToken).Size;
        if (size != header.Size)
        {
            throw new InvalidDataException("The embedded BMP image dimensions do not match its header.");
        }

        return png ? PngImage.Decode(source, destination, cancellationToken) : JpegImage.Decode(source, destination, cancellationToken);
    }
}
