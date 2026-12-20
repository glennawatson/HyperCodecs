// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Bmp;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Images;

/// <summary>Reads and writes Windows bitmap files.</summary>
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

    /// <summary>Writes an uncompressed 24-bit BMP.</summary>
    /// <param name="pixels">Packed RGB8 triplets in top-down row order.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRedGreenBlue24(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        BmpOpaqueEncoder.EncodeRgb(pixels, new(size, BmpHeader.InformationLength, BmpHeader.BlueGreenRedDepth, BmpCompression.RedGreenBlue, TopDown: false), destination, cancellationToken);

    /// <summary>Writes a 16-bit BMP with five bits per colour channel.</summary>
    /// <param name="pixels">Packed RGB8 triplets in top-down row order.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRedGreenBlue555(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        BmpOpaqueEncoder.EncodeRgb(pixels, new(size, BmpHeader.InformationLength, BmpHeader.WordDepth, BmpCompression.RedGreenBlue, TopDown: false), destination, cancellationToken);

    /// <summary>Writes a 16-bit BMP with five red and blue bits and six green bits per pixel.</summary>
    /// <param name="pixels">Packed RGB8 triplets in top-down row order.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRedGreenBlue565(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        BmpOpaqueEncoder.EncodeRgb(pixels, new(size, BmpHeader.InformationLength, BmpHeader.WordDepth, BmpCompression.BitFields, TopDown: false), destination, cancellationToken);

    /// <summary>Writes an uncompressed 32-bit BMP with a zero reserved byte per pixel.</summary>
    /// <param name="pixels">Packed RGB8 triplets in top-down row order.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRedGreenBlue32(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        BmpOpaqueEncoder.EncodeRgb(pixels, new(size, BmpHeader.InformationLength, BmpHeader.DoubleWordDepth, BmpCompression.RedGreenBlue, TopDown: false), destination, cancellationToken);

    /// <summary>Writes a 32-bit BMP with an explicit straight alpha channel.</summary>
    /// <param name="pixels">Packed straight RGBA8 pixels in top-down row order.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRedGreenBlueAlpha32(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        BmpEncoder.Encode(pixels, size, destination, cancellationToken);

    /// <summary>Writes packed pixels with explicit colour and optional alpha masks.</summary>
    /// <param name="pixels">Packed little-endian 16- or 32-bit words in top-down row order, without padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="bitsPerPixel">The number of bits per word, 16 or 32.</param>
    /// <param name="masks">Non-overlapping contiguous masks selecting each channel.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels validation and writing.</param>
    /// <exception cref="ArgumentOutOfRangeException">The requested word depth or pixel length is invalid.</exception>
    /// <exception cref="InvalidDataException">The channel masks or dimensions are invalid.</exception>
    public static void EncodeBitFields(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        int bitsPerPixel,
        BmpChannelMasks masks,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        if (bitsPerPixel is not (BmpHeader.WordDepth or BmpHeader.DoubleWordDepth))
        {
            throw new ArgumentOutOfRangeException(nameof(bitsPerPixel), bitsPerPixel, "BMP bitfields require 16- or 32-bit pixel words.");
        }

        _ = BmpMasks.Validate(masks, explicitAlpha: false, bitsPerPixel);
        var pixelBytes = bitsPerPixel / BmpHeader.IndexDepth;
        var count = size.RedGreenBlueAlphaByteCount / PixelSizes.RgbaBytes;
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, count * pixelBytes);
        var rowBytes = size.Width * pixelBytes;
        var stride = BmpOutputRows.Align(rowBytes);
        var header = new BmpHeader(size, BmpHeader.V4Length, bitsPerPixel, BmpCompression.BitFields, TopDown: true);
        BmpOutputHeader.Write(destination, header, (uint)stride * (uint)size.Height, [], [masks.Red, masks.Green, masks.Blue, masks.Alpha]);
        for (var offset = 0; offset < pixels.Length; offset += rowBytes)
        {
            BmpOutputRows.WriteStored(pixels.Slice(offset, rowBytes), destination, cancellationToken);
            BmpOutputRows.WritePadding(destination, stride - rowBytes);
        }
    }

    /// <summary>Writes an uncompressed 1-, 4-, or 8-bit indexed BMP.</summary>
    /// <param name="indices">One zero-based palette index per pixel in top-down row order.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="paletteRedGreenBlue">An RGB8 palette in index order.</param>
    /// <param name="bitsPerPixel">The index depth: 1, 4, or 8.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeIndexed(
        ReadOnlySpan<byte> indices,
        ImageSize size,
        ReadOnlySpan<byte> paletteRedGreenBlue,
        int bitsPerPixel,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        BmpIndexedEncoder.Encode(indices, size, paletteRedGreenBlue, bitsPerPixel, destination, cancellationToken);

    /// <summary>Writes a 4-bit indexed BMP using RLE4 compression.</summary>
    /// <param name="indices">One zero-based palette index per pixel in top-down row order.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="paletteRedGreenBlue">One to 16 packed RGB8 entries in index order.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRunLength4(ReadOnlySpan<byte> indices, ImageSize size, ReadOnlySpan<byte> paletteRedGreenBlue, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        BmpRunLengthEncoder.Encode(indices, size, paletteRedGreenBlue, destination, BmpCompression.RunLength4, cancellationToken);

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
        BmpRunLengthEncoder.Encode(indices, size, paletteRedGreenBlue, destination, BmpCompression.RunLength8, cancellationToken);

    /// <summary>Wraps an encoded JPEG image in a BI_JPEG bitmap.</summary>
    /// <param name="source">The complete JPEG image.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels header parsing or writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeEmbeddedJpeg(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeEmbedded(source, BmpCompression.Jpeg, destination, cancellationToken);

    /// <summary>Wraps an encoded PNG image in a BI_PNG bitmap.</summary>
    /// <param name="source">The complete PNG image.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels header parsing or writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeEmbeddedPng(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeEmbedded(source, BmpCompression.Png, destination, cancellationToken);

    /// <summary>Writes the compressed image without transcoding its payload.</summary>
    /// <param name="source">The encoded JPEG or PNG image.</param>
    /// <param name="compression">The bitmap compression identifier.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels header parsing and writing.</param>
    private static void EncodeEmbedded(ReadOnlySpan<byte> source, BmpCompression compression, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var size = ReadEmbeddedSize(source, compression == BmpCompression.Png, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        BmpOutputHeader.Write(destination, new(size, BmpHeader.InformationLength, 0, compression, TopDown: false), (uint)source.Length, [], []);
        BmpOutputRows.WriteStored(source, destination, cancellationToken);
    }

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
        if (ReadEmbeddedSize(source.Span, png, cancellationToken) != header.Size)
        {
            throw new InvalidDataException("The embedded BMP image dimensions do not match its header.");
        }

        return png ? PngImage.Decode(source, destination, cancellationToken) : JpegImage.Decode(source, destination, cancellationToken);
    }

    /// <summary>Checks the expected image signature and reads its dimensions.</summary>
    /// <param name="source">The embedded image.</param>
    /// <param name="png">Whether the payload uses PNG instead of JPEG.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The embedded dimensions.</returns>
    /// <exception cref="InvalidDataException">The signature does not match the compression code.</exception>
    private static ImageSize ReadEmbeddedSize(ReadOnlySpan<byte> source, bool png, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!(png ? PngImage.Matches(source) : JpegHeader.Matches(source)))
        {
            throw new InvalidDataException("The embedded BMP image has the wrong signature.");
        }

        return png ? PngImage.GetSize(source, cancellationToken) : JpegHeader.Read(source, sizeOnly: true, cancellationToken).Size;
    }
}
