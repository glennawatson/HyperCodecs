// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Dng;

/// <summary>Decodes embedded rendered previews in primary or child directories.</summary>
internal static class DngPreview
{
    /// <summary>The number of source channels in a red-green-blue preview.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The EOI marker terminating an abbreviated JPEG tables stream.</summary>
    private const ushort EndOfImage = 0xFFD9;

    /// <summary>Decodes an eight-bit grayscale, red-green-blue, or JPEG luma-chroma preview.</summary>
    /// <param name="source">The encoded Digital Negative.</param>
    /// <param name="selection">The selected preview directory and dimensions.</param>
    /// <param name="destination">The packed red-green-blue-alpha output in stored row order.</param>
    /// <param name="cancellationToken">Cancels preview parsing and decoding.</param>
    /// <exception cref="NotSupportedException">The preview uses an unsupported sample layout or compression.</exception>
    internal static void Decode(ReadOnlyMemory<byte> source, in DngSelection selection, Span<byte> destination, CancellationToken cancellationToken)
    {
        var (offset, size) = selection.Preview;
        var directory = new DngDirectory(source.Span, selection.Root, offset, cancellationToken);
        var channels = directory.ReadPositive(DngTags.SamplesPerPixel, 1);
        var photometric = directory.ReadScalar(DngTags.Photometric, 0);
        var compression = directory.ReadScalar(DngTags.Compression, DngRaw.Uncompressed);
        Validate(directory, channels, photometric, compression, cancellationToken);
        var raster = new DngRaster(directory, size, channels);
        if (raster.IsPlanar)
        {
            throw new NotSupportedException("Planar Digital Negative previews are not supported.");
        }

        var tables = compression == DngRaw.Jpeg ? directory.Find(DngTags.JpegTables).Data : [];
        for (var index = 0; index < raster.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var segment = raster.Segment(index);
            var data = source[raster.DataRange(source.Length, index)];
            if (compression == DngRaw.Uncompressed)
            {
                DecodeBytes(data.Span, destination, size.Width, segment, channels, cancellationToken);
            }
            else
            {
                DecodeJpeg(data, destination, size.Width, segment, tables, cancellationToken);
            }
        }
    }

    /// <summary>Checks whether joining the tables and image streams would exceed the maximum buffer size.</summary>
    /// <param name="tablesLength">The tables stream length.</param>
    /// <param name="dataLength">The image stream length.</param>
    /// <returns>Whether the sum of the two lengths does not fit in an <see cref="int"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool JoinedLengthOverflows(int tablesLength, int dataLength) => tablesLength > int.MaxValue - dataLength;

    /// <summary>Checks the preview layout and requested compression.</summary>
    /// <param name="directory">The preview image directory.</param>
    /// <param name="channels">The declared number of samples per pixel.</param>
    /// <param name="photometric">The TIFF color interpretation code.</param>
    /// <param name="compression">The TIFF compression code.</param>
    /// <param name="cancellationToken">Cancels validation of sample fields.</param>
    /// <exception cref="NotSupportedException">The preview encoding is not supported.</exception>
    private static void Validate(DngDirectory directory, int channels, ulong photometric, ulong compression, CancellationToken cancellationToken)
    {
        var expectedChannels = photometric == DngSelection.Grayscale ? 1 : RedGreenBlueChannels;
        var bits = DngRaw.ReadUniform(directory.Find(DngTags.BitsPerSample), channels, 1, cancellationToken);
        var format = DngRaw.ReadUniform(directory.Find(DngTags.SampleFormat), channels, 1, cancellationToken);
        if (channels != expectedChannels || bits != DngRaw.ByteBits || format != 1
            || compression is not (DngRaw.Uncompressed or DngRaw.Jpeg)
            || !SupportsPreviewEncoding(photometric, compression))
        {
            throw new NotSupportedException("The Digital Negative preview sample layout is not supported.");
        }
    }

    /// <summary>Matches the DNG preview photometric values to their permitted compression.</summary>
    /// <param name="photometric">The TIFF color interpretation code.</param>
    /// <param name="compression">The TIFF compression code.</param>
    /// <returns>Whether the combination can be decoded as a rendered preview.</returns>
    private static bool SupportsPreviewEncoding(ulong photometric, ulong compression) => photometric switch
    {
        DngSelection.Grayscale => true,
        DngSelection.RedGreenBlue => compression == DngRaw.Uncompressed,

        // Directory selection only offers grayscale, red-green-blue and luma-chroma previews, so the remaining code is luma-chroma.
        _ => compression == DngRaw.Jpeg,
    };

    /// <summary>Expands uncompressed grayscale or red-green-blue samples to packed red-green-blue-alpha.</summary>
    /// <param name="data">The encoded segment, including any padded tile borders.</param>
    /// <param name="destination">The packed red-green-blue-alpha output for the entire preview.</param>
    /// <param name="stride">The destination row width in pixels.</param>
    /// <param name="segment">The stored and visible bounds of the strip or tile.</param>
    /// <param name="channels">The number of source samples per pixel.</param>
    /// <param name="cancellationToken">Cancels row expansion.</param>
    /// <exception cref="InvalidDataException">The segment byte count does not match its stored dimensions.</exception>
    private static void DecodeBytes(ReadOnlySpan<byte> data, Span<byte> destination, int stride, DngSegment segment, int channels, CancellationToken cancellationToken)
    {
        var storedStride = (long)segment.StoredWidth * channels;
        if (storedStride > data.Length / segment.StoredHeight || storedStride * segment.StoredHeight != data.Length)
        {
            throw new InvalidDataException("The Digital Negative preview segment length does not match its dimensions.");
        }

        for (var row = 0; row < segment.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = data[(row * (int)storedStride)..];
            var outputOffset = (((segment.Y + row) * stride) + segment.X) * ImageSize.PixelBytes;
            DngPreviewPixels.Expand(line, destination[outputOffset..], segment.Width, channels);
        }
    }

    /// <summary>Decodes a JPEG segment and excludes edge padding from the output.</summary>
    /// <param name="data">The complete or abbreviated JPEG stream.</param>
    /// <param name="destination">The packed red-green-blue-alpha output for the entire preview.</param>
    /// <param name="stride">The destination row width in pixels.</param>
    /// <param name="segment">The stored and visible bounds of the strip or tile.</param>
    /// <param name="tables">A separate JPEG tables stream, or empty when the segment contains its tables.</param>
    /// <param name="cancellationToken">Cancels JPEG decoding and row placement.</param>
    private static void DecodeJpeg(ReadOnlyMemory<byte> data, Span<byte> destination, int stride, DngSegment segment, ReadOnlySpan<byte> tables, CancellationToken cancellationToken)
    {
        if (tables.IsEmpty)
        {
            DecodeCompleteJpeg(data, destination, stride, segment, cancellationToken);
            return;
        }

        ValidateJpegTables(data.Span, tables);
        var tablePrefix = tables[..^sizeof(ushort)];
        var imageBody = data.Span[sizeof(ushort)..];
        var length = tablePrefix.Length + imageBody.Length;
        var complete = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            tablePrefix.CopyTo(complete);
            imageBody.CopyTo(complete.AsSpan(tablePrefix.Length));
            DecodeCompleteJpeg(complete.AsMemory(0, length), destination, stride, segment, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(complete);
        }
    }

    /// <summary>Checks the markers before joining TIFF JPEG tables to the image stream.</summary>
    /// <param name="data">The abbreviated JPEG image stream.</param>
    /// <param name="tables">The separate tables stream, including SOI and EOI markers.</param>
    /// <exception cref="InvalidDataException">A stream is malformed or the joined streams would exceed the maximum buffer size.</exception>
    private static void ValidateJpegTables(ReadOnlySpan<byte> data, ReadOnlySpan<byte> tables)
    {
        if (tables.Length < sizeof(uint) || !JpegHeader.Matches(tables) || !JpegHeader.Matches(data)
            || BinaryPrimitives.ReadUInt16BigEndian(tables[^sizeof(ushort)..]) != EndOfImage
            || JoinedLengthOverflows(tables.Length, data.Length))
        {
            throw new InvalidDataException("Invalid Digital Negative preview JPEG tables.");
        }
    }

    /// <summary>Decodes self-contained JPEG data and excludes padded tile borders.</summary>
    /// <param name="data">The JPEG segment with its decoding tables.</param>
    /// <param name="destination">The packed red-green-blue-alpha output for the entire preview.</param>
    /// <param name="stride">The destination row width in pixels.</param>
    /// <param name="segment">The stored and visible bounds of the strip or tile.</param>
    /// <param name="cancellationToken">Cancels JPEG decoding and row placement.</param>
    /// <exception cref="InvalidDataException">The JPEG framing or segment dimensions are invalid.</exception>
    private static void DecodeCompleteJpeg(ReadOnlyMemory<byte> data, Span<byte> destination, int stride, DngSegment segment, CancellationToken cancellationToken)
    {
        if (!JpegHeader.Matches(data.Span))
        {
            throw new InvalidDataException("Invalid JPEG marker in Digital Negative preview segment.");
        }

        var information = JpegHeader.Read(data.Span, sizeOnly: true, cancellationToken).Size;
        if (information.Width != segment.StoredWidth || information.Height != segment.StoredHeight)
        {
            throw new InvalidDataException("The Digital Negative preview JPEG does not match its segment dimensions.");
        }

        var size = new ImageSize(segment.StoredWidth, segment.StoredHeight);
        var temporary = ArrayPool<byte>.Shared.Rent(size.RedGreenBlueAlphaByteCount);
        try
        {
            _ = JpegImage.Decode(data, temporary, cancellationToken);
            CopyVisibleRows(temporary, destination, stride, segment, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(temporary);
        }
    }

    /// <summary>Copies the visible rectangle from a decoded JPEG segment.</summary>
    /// <param name="source">The red-green-blue-alpha segment, including padded borders.</param>
    /// <param name="destination">The packed red-green-blue-alpha output for the entire preview.</param>
    /// <param name="stride">The destination row width in pixels.</param>
    /// <param name="segment">The stored and visible bounds of the strip or tile.</param>
    /// <param name="cancellationToken">Cancels row placement.</param>
    private static void CopyVisibleRows(ReadOnlySpan<byte> source, Span<byte> destination, int stride, DngSegment segment, CancellationToken cancellationToken)
    {
        for (var row = 0; row < segment.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var inputOffset = row * segment.StoredWidth * ImageSize.PixelBytes;
            var outputOffset = (((segment.Y + row) * stride) + segment.X) * ImageSize.PixelBytes;
            source.Slice(inputOffset, segment.Width * ImageSize.PixelBytes).CopyTo(destination[outputOffset..]);
        }
    }
}
