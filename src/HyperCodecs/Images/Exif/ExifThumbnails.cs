// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Exif;

/// <summary>Discovers JPEG and uncompressed thumbnails in Exif IFD1.</summary>
internal static class ExifThumbnails
{
    /// <summary>The TIFF Compression tag.</summary>
    private const ushort CompressionTag = 0x0103;

    /// <summary>The TIFF StripOffsets tag.</summary>
    private const ushort StripOffsetsTag = 0x0111;

    /// <summary>The TIFF StripByteCounts tag.</summary>
    private const ushort StripByteCountsTag = 0x0117;

    /// <summary>The Exif JPEGInterchangeFormat tag.</summary>
    private const ushort JpegOffsetTag = 0x0201;

    /// <summary>The Exif JPEGInterchangeFormatLength tag.</summary>
    private const ushort JpegLengthTag = 0x0202;

    /// <summary>The Exif code for a thumbnail encoded as a standalone baseline JPEG.</summary>
    private const ushort JpegCompression = 6;

    /// <summary>The JPEG End of Image marker.</summary>
    private const ushort JpegEnd = 0xFFD9;

    /// <summary>The total size of the JPEG boundary markers.</summary>
    private const int JpegBoundaryBytes = sizeof(ushort) + sizeof(ushort);

    /// <summary>Reads the thumbnail location without decoding its pixels.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="directory">The thumbnail directory offset.</param>
    /// <param name="littleEndian">Whether the block is little endian.</param>
    /// <param name="cancellationToken">Cancels thumbnail discovery.</param>
    /// <returns>The thumbnail's encoded data or strip layout.</returns>
    internal static ExifThumbnail Read(ReadOnlyMemory<byte> data, uint directory, bool littleEndian, CancellationToken cancellationToken)
    {
        if (directory == 0)
        {
            return default;
        }

        var compression = ExifTiff.TryGetTag(data, directory, littleEndian, CompressionTag, cancellationToken, out var value)
            ? ExifDirectories.ReadScalar(value, ExifFieldType.Short)
            : 0;
        var jpeg = compression is 0 or JpegCompression ? ReadJpeg(data, directory, littleEndian, cancellationToken) : default;
        if (!jpeg.IsEmpty)
        {
            return new(jpeg, default, default);
        }

        return compression is 0 or 1 ? ReadStrips(data, directory, littleEndian, cancellationToken) : default;
    }

    /// <summary>Reads and bounds an embedded JPEG stream.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="directory">The thumbnail directory offset.</param>
    /// <param name="littleEndian">Whether the block is little endian.</param>
    /// <param name="cancellationToken">Cancels thumbnail discovery.</param>
    /// <returns>The JPEG stream when present.</returns>
    /// <exception cref="InvalidDataException">The thumbnail is missing JPEG boundary markers.</exception>
    private static ReadOnlyMemory<byte> ReadJpeg(ReadOnlyMemory<byte> data, uint directory, bool littleEndian, CancellationToken cancellationToken)
    {
        if (!ReadPair(data, directory, littleEndian, new(JpegOffsetTag, JpegLengthTag), cancellationToken, out var offsets, out var lengths))
        {
            return default;
        }

        var start = ExifDirectories.ReadScalar(offsets, ExifFieldType.Long);
        var length = ExifDirectories.ReadScalar(lengths, ExifFieldType.Long);
        var jpeg = ExifTiff.Slice(data, start, length);
        if (jpeg.Length < JpegBoundaryBytes || !JpegHeader.Matches(jpeg.Span) || BinaryPrimitives.ReadUInt16BigEndian(jpeg.Span[^sizeof(ushort)..]) != JpegEnd)
        {
            throw new InvalidDataException("The Exif thumbnail lacks JPEG markers.");
        }

        return jpeg;
    }

    /// <summary>Reads the matching offset and length arrays for uncompressed strips.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="directory">The thumbnail directory offset.</param>
    /// <param name="littleEndian">Whether the block is little endian.</param>
    /// <param name="cancellationToken">Cancels thumbnail discovery.</param>
    /// <returns>The thumbnail strip fields when present.</returns>
    /// <exception cref="InvalidDataException">The strip array types or counts are incompatible.</exception>
    private static ExifThumbnail ReadStrips(ReadOnlyMemory<byte> data, uint directory, bool littleEndian, CancellationToken cancellationToken)
    {
        if (!ReadPair(data, directory, littleEndian, new(StripOffsetsTag, StripByteCountsTag), cancellationToken, out var offsets, out var lengths))
        {
            return default;
        }

        if (offsets.Count == 0 || offsets.Count != lengths.Count
            || offsets.Type is not (ExifFieldType.Short or ExifFieldType.Long)
            || lengths.Type is not (ExifFieldType.Short or ExifFieldType.Long))
        {
            throw new InvalidDataException("The Exif thumbnail strip fields have incompatible types or counts.");
        }

        return new(default, offsets, lengths);
    }

    /// <summary>Looks up a matched pair of thumbnail tags.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="directory">The thumbnail directory offset.</param>
    /// <param name="littleEndian">Whether the block is little endian.</param>
    /// <param name="tags">The offset and length tag numbers.</param>
    /// <param name="cancellationToken">Cancels the field lookups.</param>
    /// <param name="offsets">The offset field.</param>
    /// <param name="lengths">The length field.</param>
    /// <returns>Whether both fields are present.</returns>
    /// <exception cref="InvalidDataException">Only one of the two tags is present.</exception>
    private static bool ReadPair(
        ReadOnlyMemory<byte> data,
        uint directory,
        bool littleEndian,
        ThumbnailTags tags,
        CancellationToken cancellationToken,
        out ExifField offsets,
        out ExifField lengths)
    {
        var hasOffsets = ExifTiff.TryGetTag(data, directory, littleEndian, tags.Offset, cancellationToken, out offsets);
        var hasLengths = ExifTiff.TryGetTag(data, directory, littleEndian, tags.Length, cancellationToken, out lengths);
        if (hasOffsets != hasLengths)
        {
            throw new InvalidDataException("The Exif thumbnail has only one of its offset and length tags.");
        }

        return hasOffsets;
    }

    /// <summary>The tag numbers for a thumbnail offset and length.</summary>
    /// <param name="Offset">The offset tag number.</param>
    /// <param name="Length">The length tag number.</param>
    private readonly record struct ThumbnailTags(ushort Offset, ushort Length);
}
