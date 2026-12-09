// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Compat;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images;

/// <summary>Reads TIFF and BigTIFF pages and writes single-image TIFF files.</summary>
public static class TiffImages
{
    /// <summary>Appends a classic TIFF image with the specified compression.</summary>
    /// <param name="pixels">The exact packed, top-down RGBA8 pixels with straight alpha.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer to receive the encoded image.</param>
    /// <param name="compression">The compression used for image strips.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, pixel count, or compression are outside the supported range.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, TiffEncodingCompression compression, CancellationToken cancellationToken) =>
        TiffEncoder.Encode(pixels, size, destination, compression, cancellationToken);

    /// <summary>Appends a classic TIFF with centered, full-range luma-chroma and no alpha channel.</summary>
    /// <param name="pixels">The exact top-down RGBA8 raster. The alpha bytes are ignored.</param>
    /// <param name="size">Dimensions divisible by the selected horizontal and vertical sampling factors.</param>
    /// <param name="destination">The forward-only output writer.</param>
    /// <param name="subsampling">The spacing of the chroma samples.</param>
    /// <param name="compression">Uncompressed, LZW, Deflate, or Zstandard without prediction.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel count, sampling, compression or classic TIFF size is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeLumaChroma(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        TiffChromaSubsampling subsampling,
        TiffEncodingCompression compression,
        CancellationToken cancellationToken) =>
        TiffLumaChromaEncoder.Encode(pixels, size, destination, subsampling, compression, cancellationToken);

    /// <summary>Appends a classic TIFF with baseline JPEG luma-chroma strips and one shared table set.</summary>
    /// <param name="pixels">The exact top-down RGBA8 raster. Alpha is not stored.</param>
    /// <param name="size">The visible dimensions, with a maximum width of 65,535.</param>
    /// <param name="destination">The forward-only TIFF writer.</param>
    /// <param name="quality">The JPEG quality from 1 to 100.</param>
    /// <param name="subsampling">The chroma resolution; odd edges are padded only within the JPEG coding units.</param>
    /// <param name="cancellationToken">Cancels encoding or output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeJpeg(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        int quality,
        JpegChromaSubsampling subsampling,
        CancellationToken cancellationToken) =>
        TiffJpegEncoder.Encode(new(pixels, size, JpegEncoderSampling.ForColour(subsampling), JpegEncoderLayout.RedGreenBlueUnused32), quality, destination, cancellationToken);

    /// <summary>Appends a classic TIFF with baseline JPEG grayscale strips and one shared table set.</summary>
    /// <param name="pixels">One top-down grayscale byte per pixel, with black at zero.</param>
    /// <param name="size">The visible dimensions, with a maximum width of 65,535.</param>
    /// <param name="destination">The forward-only TIFF writer.</param>
    /// <param name="quality">The JPEG quality from 1 to 100.</param>
    /// <param name="cancellationToken">Cancels encoding or output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeJpegGray(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        int quality,
        CancellationToken cancellationToken) =>
        TiffJpegEncoder.Encode(new(pixels, size, JpegEncoderSampling.Gray, JpegEncoderLayout.Gray), quality, destination, cancellationToken);

    /// <summary>Appends a classic TIFF with independently decodable baseline JPEG color tiles and one shared table set.</summary>
    /// <param name="pixels">The exact top-down RGBA8 raster. Alpha is not stored.</param>
    /// <param name="size">The visible dimensions, without edge padding.</param>
    /// <param name="tileSize">The stored tile dimensions. Both must be positive multiples of 16 and at most 65,535.</param>
    /// <param name="destination">The forward-only TIFF writer.</param>
    /// <param name="quality">The JPEG quality from 1 to 100.</param>
    /// <param name="subsampling">The chroma resolution of each tile.</param>
    /// <param name="cancellationToken">Cancels encoding or output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeJpegTiles(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        ImageSize tileSize,
        IBufferWriter<byte> destination,
        int quality,
        JpegChromaSubsampling subsampling,
        CancellationToken cancellationToken) =>
        TiffJpegEncoder.EncodeTiles(new(pixels, size, JpegEncoderSampling.ForColour(subsampling), JpegEncoderLayout.RedGreenBlueUnused32), tileSize, quality, destination, cancellationToken);

    /// <summary>Appends a classic TIFF with independently decodable baseline JPEG grayscale tiles and one shared table set.</summary>
    /// <param name="pixels">One top-down grayscale byte per visible pixel, with black at zero.</param>
    /// <param name="size">The visible dimensions, without edge padding.</param>
    /// <param name="tileSize">The stored tile dimensions. Both must be positive multiples of 16 and at most 65,535.</param>
    /// <param name="destination">The forward-only TIFF writer.</param>
    /// <param name="quality">The JPEG quality from 1 to 100.</param>
    /// <param name="cancellationToken">Cancels encoding or output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeJpegGrayTiles(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        ImageSize tileSize,
        IBufferWriter<byte> destination,
        int quality,
        CancellationToken cancellationToken) =>
        TiffJpegEncoder.EncodeTiles(new(pixels, size, JpegEncoderSampling.Gray, JpegEncoderLayout.Gray), tileSize, quality, destination, cancellationToken);

    /// <summary>Counts the image directories in the main page chain.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The number of pages.</returns>
    /// <exception cref="InvalidDataException">The file has no readable page chain.</exception>
    public static int GetPageCount(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return TiffDirectoryReader.CountPages(source.Span, cancellationToken);
    }

    /// <summary>Reads the stored dimensions of a page without decoding its pixels.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The page dimensions in stored row and column order.</returns>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        cancellationToken.ThrowIfCancellationRequested();
        return TiffPageLayout.GetSize(source, pageIndex, cancellationToken);
    }

    /// <summary>Opens a bilevel, grayscale, red-green-blue, palette, or cyan-magenta-yellow-black page for packed output without a red-green-blue-alpha raster.</summary>
    /// <param name="source">The classic TIFF or BigTIFF file, which must remain unchanged while the returned view is in use.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="cancellationToken">Cancels directory and layout discovery.</param>
    /// <returns>The page dimensions, packed output format, and decoder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index is negative or does not exist.</exception>
    /// <exception cref="NotSupportedException">The page uses JPEG compression or a photometric interpretation outside this raster path.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TiffRaster OpenRaster(ReadOnlyMemory<byte> source, int pageIndex, CancellationToken cancellationToken) =>
        OpenRaster(source, pageIndex, TiffRasterConversion.Nearest, cancellationToken);

    /// <summary>Opens a TIFF page for packed byte output with an explicit conversion rule.</summary>
    /// <param name="source">The encoded TIFF or BigTIFF.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="conversion">How the decoder reduces unsigned 16-bit samples and converts cyan-magenta-yellow-black and associated alpha.</param>
    /// <param name="cancellationToken">Cancels directory and layout discovery.</param>
    /// <returns>The page dimensions, packed output format, and decoder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index or conversion is invalid.</exception>
    /// <exception cref="NotSupportedException">The page uses JPEG compression or a photometric interpretation outside this raster path.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TiffRaster OpenRaster(ReadOnlyMemory<byte> source, int pageIndex, TiffRasterConversion conversion, CancellationToken cancellationToken) =>
        OpenRasterCore(source.Span, MemoryInput.GetOwner(source), pageIndex, conversion, cancellationToken);

    /// <summary>Opens a TIFF page for packed byte output without copying the encoded file.</summary>
    /// <param name="source">The encoded TIFF or BigTIFF. Keep its bytes unchanged while using the returned view.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="conversion">How the decoder reduces unsigned 16-bit samples and converts cyan-magenta-yellow-black and associated alpha.</param>
    /// <param name="cancellationToken">Cancels directory and layout discovery.</param>
    /// <returns>The page dimensions, packed output format, and decoder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index or conversion is invalid.</exception>
    /// <exception cref="NotSupportedException">The page uses JPEG compression or a photometric interpretation outside this raster path.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TiffRaster OpenRasterSpan(ReadOnlySpan<byte> source, int pageIndex, TiffRasterConversion conversion, CancellationToken cancellationToken) =>
        OpenRasterCore(source, null, pageIndex, conversion, cancellationToken);

    /// <summary>Writes a TIFF page as packed straight-alpha RGBA8, in stored row and column order.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels page decoding.</param>
    /// <returns>The page dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short for the page.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the source.</exception>
    /// <exception cref="InvalidDataException">The page is damaged or cannot be converted to RGBA8.</exception>
    /// <exception cref="NotSupportedException">The page uses an unsupported sample layout or compression.</exception>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, int pageIndex, Span<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        cancellationToken.ThrowIfCancellationRequested();
        var layout = TiffPageLayout.Read(source.Span, pageIndex, cancellationToken);
        var size = layout.Geometry.Size;
        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        var output = destination[..length];
        if (source.Span.Overlaps(output))
        {
            throw new ArgumentException("The destination overlaps the encoded TIFF.", nameof(destination));
        }

        TiffPagePixels.Decode(source.Span, layout, output, cancellationToken);
        GC.KeepAlive(MemoryInput.GetOwner(source));
        return size;
    }

    /// <summary>Decodes a bilevel TIFF page without expanding it to red-green-blue-alpha.</summary>
    /// <param name="source">The classic TIFF or BigTIFF file.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="destination">Receives byte-aligned rows in stored order, most significant bit first. One means white; unused bits are zero.</param>
    /// <param name="cancellationToken">Cancels directory parsing and segment decoding.</param>
    /// <returns>The dimensions of the decoded page.</returns>
    /// <exception cref="NotSupportedException">The page is not unsigned one-bit grayscale.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page index is invalid or the destination is too short.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the encoded TIFF.</exception>
    public static ImageSize DecodeBilevel(ReadOnlyMemory<byte> source, int pageIndex, Span<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        cancellationToken.ThrowIfCancellationRequested();
        var layout = TiffPageLayout.Read(source.Span, pageIndex, cancellationToken);
        if (!layout.Samples.IsBilevel)
        {
            throw new NotSupportedException("Packed TIFF decoding requires unsigned one-bit grayscale.");
        }

        var size = layout.Geometry.Size;
        var length = size.BilevelByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        var output = destination[..length];
        if (source.Span.Overlaps(output))
        {
            throw new ArgumentException("The destination overlaps the encoded TIFF.", nameof(destination));
        }

        TiffBilevelPage.Decode(source.Span, in layout, output, cancellationToken);
        GC.KeepAlive(MemoryInput.GetOwner(source));
        return size;
    }

    /// <summary>Checks for the classic TIFF or BigTIFF signature.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the image starts with a TIFF signature.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => TiffDirectoryReader.Matches(source);

    /// <summary>Reads the page layout and records the optional owner of the borrowed file.</summary>
    /// <param name="source">The encoded TIFF or BigTIFF.</param>
    /// <param name="sourceOwner">The owner when the span is backed by a memory manager.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="conversion">The packed sample conversion rule.</param>
    /// <param name="cancellationToken">Cancels directory and layout discovery.</param>
    /// <returns>The validated page view.</returns>
    private static TiffRaster OpenRasterCore(ReadOnlySpan<byte> source, MemoryManager<byte>? sourceOwner, int pageIndex, TiffRasterConversion conversion, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)conversion, (uint)TiffRasterConversion.Truncate, nameof(conversion));
        cancellationToken.ThrowIfCancellationRequested();
        var layout = TiffPageLayout.Read(source, pageIndex, cancellationToken);
        return new(source, sourceOwner, layout, new(TiffNativeRows.SelectFormat(in layout), conversion));
    }
}
