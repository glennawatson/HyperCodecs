// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Exif;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images;

/// <summary>Opens Exif metadata from a JPEG or a classic TIFF metadata block.</summary>
public static class ExifMetadataReader
{
    /// <summary>The JPEG start-of-scan marker code.</summary>
    private const byte StartOfScan = 0xDA;

    /// <summary>The JPEG end-of-image marker code.</summary>
    private const byte EndOfImage = 0xD9;

    /// <summary>Reads an Exif block, with or without the JPEG APP1 identifier.</summary>
    /// <param name="source">The Exif payload or classic TIFF. Keep the data unchanged while using the result.</param>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>The metadata and thumbnail views.</returns>
    /// <exception cref="InvalidDataException">The TIFF header, directory structure or thumbnail information is invalid.</exception>
    public static ExifMetadata Read(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Span.StartsWith(ExifApplicationSegment1.Identifier))
        {
            source = source[ExifApplicationSegment1.Identifier.Length..];
        }

        var littleEndian = ReadByteOrder(source.Span);
        var primary = ExifTiff.ReadLong(source.Span[ExifTiff.PrimaryPointerOffset..], littleEndian);
        var directories = ExifDirectories.Read(source, primary, littleEndian, cancellationToken);
        var orientation = ExifDirectories.ReadOrientation(source, primary, littleEndian, cancellationToken);
        var thumbnail = ExifThumbnails.Read(source, directories.Thumbnail, littleEndian, cancellationToken);
        return new(source, directories, littleEndian, orientation, thumbnail);
    }

    /// <summary>Finds the Exif APP1 segment before the first scan of a JPEG.</summary>
    /// <param name="source">The JPEG file. Keep the data unchanged while using the result.</param>
    /// <param name="cancellationToken">Cancels the segment search and metadata parsing.</param>
    /// <param name="metadata">The metadata and thumbnail views when found.</param>
    /// <returns>Whether Exif metadata was found in a JPEG.</returns>
    /// <exception cref="InvalidDataException">The JPEG header or Exif metadata is malformed.</exception>
    public static bool TryReadJpeg(ReadOnlyMemory<byte> source, CancellationToken cancellationToken, out ExifMetadata metadata)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (JpegHeader.Matches(source.Span) && FindJpegBlock(source, cancellationToken) is { IsEmpty: false } block)
        {
            metadata = Read(block, cancellationToken);
            return true;
        }

        metadata = default;
        return false;
    }

    /// <summary>Finds the bounded APP1 payload with an Exif identifier.</summary>
    /// <param name="source">The JPEG file.</param>
    /// <param name="cancellationToken">Cancels the marker search.</param>
    /// <returns>The matching APP1 payload, or empty memory when there is none.</returns>
    /// <exception cref="InvalidDataException">The JPEG header is incomplete.</exception>
    private static ReadOnlyMemory<byte> FindJpegBlock(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        var remaining = source.Span[sizeof(ushort)..];
        while (!remaining.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = (byte)JpegHeader.ReadMarker(ref remaining);
            if (marker is StartOfScan or EndOfImage)
            {
                return default;
            }

            var start = source.Length - remaining.Length + sizeof(ushort);
            var segment = JpegHeader.ReadSegment(ref remaining);
            if (marker == ExifApplicationSegment1.Marker && segment.StartsWith(ExifApplicationSegment1.Identifier))
            {
                return source.Slice(start, segment.Length);
            }
        }

        throw new InvalidDataException("The JPEG header ends before a scan or end marker.");
    }

    /// <summary>Checks the TIFF header and reads its byte order.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <returns>Whether the TIFF block is little endian.</returns>
    /// <exception cref="InvalidDataException">The Exif TIFF header is incomplete or invalid.</exception>
    private static bool ReadByteOrder(ReadOnlySpan<byte> data)
    {
        if (data.Length < ExifTiff.HeaderLength)
        {
            throw new InvalidDataException("The Exif TIFF header is truncated.");
        }

        var littleEndian = data.StartsWith("II"u8);
        if ((!littleEndian && !data.StartsWith("MM"u8)) || ExifTiff.ReadShort(data[sizeof(ushort)..], littleEndian) != ExifTiff.ClassicTiff)
        {
            throw new InvalidDataException("Invalid Exif TIFF byte order or identifier.");
        }

        return littleEndian;
    }
}
