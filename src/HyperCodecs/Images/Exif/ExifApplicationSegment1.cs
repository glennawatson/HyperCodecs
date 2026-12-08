// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Exif;

/// <summary>Frames the classic TIFF block of a CIPA Exif JPEG segment.</summary>
internal static class ExifApplicationSegment1
{
    /// <summary>The JPEG APP1 marker code.</summary>
    internal const byte Marker = 0xE1;

    /// <summary>The marker, length field and identifying bytes before the TIFF header.</summary>
    internal const int PrefixLength = sizeof(ushort) + sizeof(ushort) + IdentifierLength;

    /// <summary>The largest TIFF block that fits after the identifier and length field.</summary>
    internal const int MaximumTiffBytes = ushort.MaxValue - sizeof(ushort) - IdentifierLength;

    /// <summary>The byte count of the Exif identifier and its two zero bytes.</summary>
    private const int IdentifierLength = 6;

    /// <summary>Gets the identifier before the TIFF block.</summary>
    internal static ReadOnlySpan<byte> Identifier => "Exif\0\0"u8;

    /// <summary>Gets primary TIFF raster tags that cannot be emitted for a JPEG image.</summary>
    private static ReadOnlySpan<ushort> PrimaryRasterTags =>
    [

        // CIPA Exif 2.3 Table 17 lists the primary image fields reserved for TIFF or JPEG markers.
        0x0100, 0x0101, 0x0102, 0x0103, 0x0106, 0x0111, 0x0115, 0x0116, 0x0117, 0x011C, 0x0201, 0x0202, 0x0212,
    ];

    /// <summary>Checks that the snapshot can be framed as JPEG metadata without converting its TIFF directories.</summary>
    /// <param name="metadata">The source snapshot.</param>
    /// <param name="cancellationToken">Cancels directory and strip validation.</param>
    /// <exception cref="NotSupportedException">The primary directory describes TIFF pixels or the thumbnail links to another page.</exception>
    internal static void Validate(in ExifMetadata metadata, CancellationToken cancellationToken)
    {
        var littleEndian = metadata.IsLittleEndian;
        var directories = metadata.DirectoryOffsets;
        var primary = ExifTiff.ReadDirectory(metadata.TiffBlock, directories.Primary, littleEndian).Span;
        ValidatePrimary(primary[..^sizeof(uint)], littleEndian, cancellationToken);
        if (directories.Thumbnail != 0)
        {
            ValidateThumbnail(in metadata, cancellationToken);
        }
    }

    /// <summary>Writes the APP1 prefix described by CIPA Exif 2.3 Figure 30.</summary>
    /// <param name="destination">The new segment, including room for its prefix.</param>
    /// <param name="length">The complete segment length, including the marker.</param>
    internal static void WritePrefix(Span<byte> destination, int length)
    {
        const int IdentifierOffset = sizeof(ushort) + sizeof(ushort);
        destination[0] = byte.MaxValue;
        destination[1] = Marker;
        BinaryPrimitives.WriteUInt16BigEndian(destination[sizeof(ushort)..], (ushort)(length - sizeof(ushort)));
        Identifier.CopyTo(destination[IdentifierOffset..]);
    }

    /// <summary>Rejects TIFF raster tags in a JPEG's primary image directory.</summary>
    /// <param name="fields">The primary fields, excluding the next-directory pointer.</param>
    /// <param name="littleEndian">Whether the TIFF block is little endian.</param>
    /// <param name="cancellationToken">Cancels the field scan.</param>
    /// <exception cref="NotSupportedException">A field describes TIFF pixels or duplicates JPEG marker data.</exception>
    private static void ValidatePrimary(ReadOnlySpan<byte> fields, bool littleEndian, CancellationToken cancellationToken)
    {
        for (var index = 0; index < fields.Length; index += ExifTiff.EntryLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tag = ExifTiff.ReadShort(fields[index..], littleEndian);
            if (PrimaryRasterTags.Contains(tag))
            {
                throw new NotSupportedException("An Exif APP1 segment cannot contain primary TIFF raster fields.");
            }
        }
    }

    /// <summary>Rejects extra TIFF pages and checks that an uncompressed thumbnail is contained in the block.</summary>
    /// <param name="metadata">The snapshot and its thumbnail.</param>
    /// <param name="cancellationToken">Cancels thumbnail validation.</param>
    /// <exception cref="NotSupportedException">A directory follows the thumbnail directory.</exception>
    private static void ValidateThumbnail(in ExifMetadata metadata, CancellationToken cancellationToken)
    {
        var directory = ExifTiff.ReadDirectory(metadata.TiffBlock, metadata.DirectoryOffsets.Thumbnail, metadata.IsLittleEndian).Span;
        if (ExifTiff.ReadLong(directory[^sizeof(uint)..], metadata.IsLittleEndian) != 0)
        {
            throw new NotSupportedException("An Exif APP1 segment cannot contain additional TIFF pages.");
        }

        for (var index = 0; index < metadata.ThumbnailStripCount; index++)
        {
            _ = metadata.GetThumbnailStrip(index, cancellationToken);
        }
    }
}
