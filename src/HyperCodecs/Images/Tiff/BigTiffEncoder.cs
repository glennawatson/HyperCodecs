// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes single-page BigTIFF images.</summary>
public static class BigTiffEncoder
{
    /// <summary>The maximum bytes requested from the caller's buffer writer at once.</summary>
    private const int WriteBlockBytes = 16_384;

    /// <summary>Writes a little-endian BigTIFF from a packed raster without buffering the whole image.</summary>
    /// <param name="pixels">A readable stream positioned at the first pixel, in top-down straight-alpha RGBA8 order.</param>
    /// <param name="size">The positive image dimensions in pixels.</param>
    /// <param name="destination">A different writable stream positioned where the BigTIFF header should be appended.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    /// <returns>The encoding operation. Neither stream is closed or repositioned by a seek.</returns>
    /// <exception cref="ArgumentNullException">One of the streams is null.</exception>
    /// <exception cref="ArgumentException">The streams cannot be used for input and output, respectively, or are the same stream.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions are not positive or the output would exceed 64-bit offsets.</exception>
    /// <exception cref="EndOfStreamException">The pixel source ends before the specified raster is complete.</exception>
    public static ValueTask EncodeAsync(Stream pixels, ImageSize size, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(destination);
        if (!pixels.CanRead || !destination.CanWrite || ReferenceEquals(pixels, destination))
        {
            throw new ArgumentException("BigTIFF encoding requires different readable input and writable output streams.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return BigTiffStreamWriter.WriteAsync(pixels, size, destination, BigTiffStripLayout.Create(size), cancellationToken);
    }

    /// <summary>Appends a little-endian BigTIFF with horizontally predicted Deflate strips.</summary>
    /// <param name="pixels">The exact top-down, packed straight-alpha RGBA8 image.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    public static void EncodeDeflate(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        BigTiffCompressedStrips.Write(pixels, size, destination, TiffEncodingCompression.Deflate, cancellationToken);
    }

    /// <summary>Appends a little-endian BigTIFF with independently compressed Zstandard strips.</summary>
    /// <param name="pixels">The exact top-down, packed straight-alpha RGBA8 image.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    public static void EncodeZstandard(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        BigTiffCompressedStrips.Write(pixels, size, destination, TiffEncodingCompression.Zstandard, cancellationToken);
    }

    /// <summary>Streams a Deflate-compressed BigTIFF without buffering the complete raster.</summary>
    /// <param name="pixels">A readable stream at the first top-down straight-alpha RGBA8 pixel.</param>
    /// <param name="size">The positive image dimensions in pixels.</param>
    /// <param name="destination">A different seekable output positioned at the start of the new image.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    /// <returns>The encoding operation. On success the destination is positioned just after the image. Neither stream is closed.</returns>
    /// <exception cref="ArgumentNullException">A stream is null.</exception>
    /// <exception cref="ArgumentException">The streams are the same or do not have the required capabilities.</exception>
    /// <exception cref="EndOfStreamException">The pixel source ends before the specified raster is complete.</exception>
    public static ValueTask EncodeDeflateAsync(Stream pixels, ImageSize size, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(destination);
        if (!pixels.CanRead || !destination.CanWrite || !destination.CanSeek || ReferenceEquals(pixels, destination))
        {
            throw new ArgumentException("Deflate BigTIFF encoding requires different readable input and seekable, writable output streams.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var layout = BigTiffStripLayout.Create(size, TiffDeflateRaster.TargetStripBytes);
        return BigTiffDeflateStream.WriteAsync(pixels, destination, size, layout, cancellationToken);
    }

    /// <summary>Writes a BigTIFF with baseline JPEG color strips, discarding alpha.</summary>
    /// <param name="pixels">A readable stream at the first top-down packed RGBA8 pixel.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="destination">A different writable, seekable stream positioned at the start of the new image.</param>
    /// <param name="quality">JPEG quality from 1 through 100.</param>
    /// <param name="subsampling">The spacing of the chroma samples.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    /// <returns>The encoding operation. Both streams remain open.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask EncodeJpegAsync(Stream pixels, ImageSize size, Stream destination, int quality, JpegChromaSubsampling subsampling, CancellationToken cancellationToken) =>
        BigTiffJpegStream.Encode(pixels, size, destination, new(quality, JpegEncoderSampling.ForColour(subsampling), null), cancellationToken);

    /// <summary>Writes a BigTIFF with baseline JPEG grayscale strips.</summary>
    /// <param name="pixels">A readable stream at the first top-down 8-bit grayscale pixel.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="destination">A different writable, seekable stream positioned at the start of the new image.</param>
    /// <param name="quality">JPEG quality from 1 through 100.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    /// <returns>The encoding operation. Both streams remain open.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask EncodeJpegGrayAsync(Stream pixels, ImageSize size, Stream destination, int quality, CancellationToken cancellationToken) =>
        BigTiffJpegStream.Encode(pixels, size, destination, new(quality, JpegEncoderSampling.Gray, null), cancellationToken);

    /// <summary>Writes a BigTIFF with baseline JPEG color tiles, discarding alpha.</summary>
    /// <param name="pixels">A readable stream at the first top-down packed RGBA8 pixel. Multiple tile columns require seeking.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="tileSize">The stored tile dimensions in pixels, each a positive multiple of 16.</param>
    /// <param name="destination">A different writable, seekable stream positioned at the start of the new image.</param>
    /// <param name="quality">JPEG quality from 1 through 100.</param>
    /// <param name="subsampling">The spacing of the chroma samples.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    /// <returns>The encoding operation. Both streams remain open.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask EncodeJpegTilesAsync(
        Stream pixels,
        ImageSize size,
        ImageSize tileSize,
        Stream destination,
        int quality,
        JpegChromaSubsampling subsampling,
        CancellationToken cancellationToken) =>
        BigTiffJpegStream.Encode(pixels, size, destination, new(quality, JpegEncoderSampling.ForColour(subsampling), tileSize), cancellationToken);

    /// <summary>Writes a BigTIFF with baseline JPEG grayscale tiles.</summary>
    /// <param name="pixels">A readable stream at the first top-down 8-bit grayscale pixel. Multiple tile columns require seeking.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="tileSize">The stored tile dimensions in pixels, each a positive multiple of 16.</param>
    /// <param name="destination">A different writable, seekable stream positioned at the start of the new image.</param>
    /// <param name="quality">JPEG quality from 1 through 100.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    /// <returns>The encoding operation. Both streams remain open.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask EncodeJpegGrayTilesAsync(Stream pixels, ImageSize size, ImageSize tileSize, Stream destination, int quality, CancellationToken cancellationToken) =>
        BigTiffJpegStream.Encode(pixels, size, destination, new(quality, JpegEncoderSampling.Gray, tileSize), cancellationToken);

    /// <summary>Appends a little-endian BigTIFF directly to the caller's writer.</summary>
    /// <param name="pixels">The exact top-down, packed straight-alpha RGBA8 image.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="destination">The destination buffer writer.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        var layout = BigTiffStripLayout.Create(size);
        BigTiffDirectoryWriter.Write(destination.GetSpan(BigTiffDirectoryWriter.MetadataBytes), size, layout);
        destination.Advance(BigTiffDirectoryWriter.MetadataBytes);
        if (layout.Count > 1)
        {
            WriteTable(destination, layout, offsets: true, cancellationToken);
            WriteTable(destination, layout, offsets: false, cancellationToken);
        }

        WritePixels(pixels, destination, layout, cancellationToken);
    }

    /// <summary>Appends one table in bounded blocks.</summary>
    /// <param name="destination">The destination buffer writer.</param>
    /// <param name="layout">The strip layout.</param>
    /// <param name="offsets">Whether to write offsets rather than byte counts.</param>
    /// <param name="cancellationToken">Cancels between table writes.</param>
    private static void WriteTable(
        IBufferWriter<byte> destination,
        BigTiffStripLayout layout,
        bool offsets,
        CancellationToken cancellationToken)
    {
        const int ValuesPerBlock = WriteBlockBytes / sizeof(ulong);
        var first = 0;
        while (first < layout.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = Math.Min(layout.Count - first, ValuesPerBlock);
            var length = values * sizeof(ulong);
            BigTiffDirectoryWriter.WriteStripValues(destination.GetSpan(length)[..length], layout, first, offsets);
            destination.Advance(length);
            first += values;
        }
    }

    /// <summary>Writes complete strips and inserts zeroes only when needed for the next strip's alignment.</summary>
    /// <param name="pixels">The packed source raster.</param>
    /// <param name="destination">The destination buffer writer.</param>
    /// <param name="layout">The strip layout.</param>
    /// <param name="cancellationToken">Cancels between bounded writes.</param>
    private static void WritePixels(
        ReadOnlySpan<byte> pixels,
        IBufferWriter<byte> destination,
        BigTiffStripLayout layout,
        CancellationToken cancellationToken)
    {
        var padding = layout.Padding;
        if (padding > 0)
        {
            var fullBytes = (int)layout.FullBytes;
            for (var strip = 1; strip < layout.Count; strip++)
            {
                ImageBufferWrites.Write(pixels[..fullBytes], destination, WriteBlockBytes, cancellationToken);
                destination.GetSpan(padding)[..padding].Clear();
                destination.Advance(padding);
                pixels = pixels[fullBytes..];
            }
        }

        ImageBufferWrites.Write(pixels, destination, WriteBlockBytes, cancellationToken);
    }
}
