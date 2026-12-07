// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Exif;

/// <summary>Reads the directory links and primary image orientation.</summary>
internal static class ExifDirectories
{
    /// <summary>The TIFF Orientation tag.</summary>
    private const ushort OrientationTag = 0x0112;

    /// <summary>The Exif IFD pointer in the primary TIFF directory.</summary>
    private const ushort ExifPointer = 0x8769;

    /// <summary>The GPS IFD pointer in the primary TIFF directory.</summary>
    private const ushort GpsPointer = 0x8825;

    /// <summary>The interoperability IFD pointer in the Exif directory.</summary>
    private const ushort InteroperabilityPointer = 0xA005;

    /// <summary>Reads the locations of the standardized Exif directories.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="primary">The primary IFD offset.</param>
    /// <param name="littleEndian">Whether the block is little endian.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The known directory offsets.</returns>
    internal static ExifDirectoryOffsets Read(ReadOnlyMemory<byte> data, uint primary, bool littleEndian, CancellationToken cancellationToken)
    {
        var primaryIfd = ExifTiff.ReadDirectory(data, primary, littleEndian);
        var thumbnail = ExifTiff.ReadLong(primaryIfd.Span[^sizeof(uint)..], littleEndian);
        var exif = ReadPointer(data, primary, littleEndian, ExifPointer, cancellationToken);
        var gps = ReadPointer(data, primary, littleEndian, GpsPointer, cancellationToken);
        var interop = ReadPointer(data, exif, littleEndian, InteroperabilityPointer, cancellationToken);
        CheckDistinctOffsets(primary, exif, gps, interop, thumbnail);
        if (thumbnail != 0)
        {
            _ = ExifTiff.ReadDirectory(data, thumbnail, littleEndian);
        }

        return new(primary, exif, gps, interop, thumbnail);
    }

    /// <summary>Reads the primary Orientation tag, defaulting to top left when absent.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="primary">The primary IFD offset.</param>
    /// <param name="littleEndian">Whether the block is little endian.</param>
    /// <param name="cancellationToken">Cancels the tag lookup.</param>
    /// <returns>The stored image orientation.</returns>
    /// <exception cref="InvalidDataException">The orientation is not defined by Exif.</exception>
    internal static ExifOrientation ReadOrientation(ReadOnlyMemory<byte> data, uint primary, bool littleEndian, CancellationToken cancellationToken)
    {
        if (!ExifTiff.TryGetTag(data, primary, littleEndian, OrientationTag, cancellationToken, out var value))
        {
            return ExifOrientation.TopLeft;
        }

        var orientation = (ExifOrientation)ReadScalar(value, ExifFieldType.Short);
        return orientation is >= ExifOrientation.TopLeft and <= ExifOrientation.LeftBottom
            ? orientation
            : throw new InvalidDataException("The Exif orientation is out of range.");
    }

    /// <summary>Reads a scalar tag value after validating its declared type and count.</summary>
    /// <param name="field">The scalar field.</param>
    /// <param name="type">The required type.</param>
    /// <returns>The unsigned scalar value.</returns>
    /// <exception cref="InvalidDataException">The tag has the wrong type or count.</exception>
    internal static uint ReadScalar(in ExifField field, ExifFieldType type) =>
        field.Count == 1 && field.Type == type
            ? field.GetUnsignedValue(0)
            : throw new InvalidDataException("An Exif scalar field has the wrong type or count.");

    /// <summary>Reads and bounds a subordinate directory pointer, if present.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="directory">The directory containing the tag.</param>
    /// <param name="littleEndian">Whether the block is little endian.</param>
    /// <param name="tag">The IFD pointer tag number.</param>
    /// <param name="cancellationToken">Cancels the pointer lookup.</param>
    /// <returns>The referenced directory offset or zero.</returns>
    private static uint ReadPointer(ReadOnlyMemory<byte> data, uint directory, bool littleEndian, ushort tag, CancellationToken cancellationToken)
    {
        if (!ExifTiff.TryGetTag(data, directory, littleEndian, tag, cancellationToken, out var value))
        {
            return 0;
        }

        var offset = ReadScalar(value, ExifFieldType.Long);
        _ = ExifTiff.ReadDirectory(data, offset, littleEndian);
        return offset;
    }

    /// <summary>Rejects reused offsets, including directory links back to the parent.</summary>
    /// <param name="primary">The primary directory offset.</param>
    /// <param name="exif">The camera metadata directory offset.</param>
    /// <param name="gps">The geographic metadata directory offset.</param>
    /// <param name="interop">The interoperability directory offset.</param>
    /// <param name="thumbnail">The thumbnail directory offset.</param>
    /// <exception cref="InvalidDataException">Two directories share an offset.</exception>
    private static void CheckDistinctOffsets(uint primary, uint exif, uint gps, uint interop, uint thumbnail)
    {
        ReadOnlySpan<uint> offsets = [primary, exif, gps, interop, thumbnail];
        for (var index = 1; index < offsets.Length; index++)
        {
            if (offsets[index] != 0 && offsets[..index].Contains(offsets[index]))
            {
                throw new InvalidDataException("Exif directories share an offset.");
            }
        }
    }
}
