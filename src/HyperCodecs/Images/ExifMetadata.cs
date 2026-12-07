// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Exif;

namespace HyperCodecs.Images;

/// <summary>Reads metadata and thumbnail data in place from an Exif block.</summary>
[DebuggerDisplay("{Orientation}, thumbnail JPEG bytes = {JpegThumbnail.Length}, strips = {ThumbnailStripCount}")]
public readonly record struct ExifMetadata
{
    /// <summary>The TIFF block containing the directories and field data.</summary>
    private readonly ReadOnlyMemory<byte> _data;

    /// <summary>The known directory locations.</summary>
    private readonly ExifDirectoryOffsets _directories;

    /// <summary>The validated strip offset field, if the thumbnail is uncompressed.</summary>
    private readonly ExifField _stripOffsets;

    /// <summary>The validated strip length field, if the thumbnail is uncompressed.</summary>
    private readonly ExifField _stripLengths;

    /// <summary>Initializes a new instance of the <see cref="ExifMetadata"/> struct.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="directories">The directory locations.</param>
    /// <param name="littleEndian">Whether the block is little endian.</param>
    /// <param name="orientation">The primary image orientation.</param>
    /// <param name="thumbnail">The thumbnail JPEG or strip layout.</param>
    internal ExifMetadata(ReadOnlyMemory<byte> data, ExifDirectoryOffsets directories, bool littleEndian, ExifOrientation orientation, in ExifThumbnail thumbnail)
    {
        _data = data;
        _directories = directories;
        IsLittleEndian = littleEndian;
        Orientation = orientation;
        JpegThumbnail = thumbnail.Jpeg;
        _stripOffsets = thumbnail.StripOffsets;
        _stripLengths = thumbnail.StripLengths;
    }

    /// <summary>Gets the orientation of the main image, or top left when not stored.</summary>
    public ExifOrientation Orientation { get; }

    /// <summary>Gets a value indicating whether multibyte fields use little-endian byte order.</summary>
    public bool IsLittleEndian { get; }

    /// <summary>Gets the complete thumbnail JPEG, or empty memory when no JPEG thumbnail is stored.</summary>
    public ReadOnlyMemory<byte> JpegThumbnail { get; }

    /// <summary>Gets the number of strips in an uncompressed thumbnail, or zero when none is stored.</summary>
    public int ThumbnailStripCount => (int)_stripOffsets.Count;

    /// <summary>Gets the original bytes with offsets relative to the start of the TIFF header.</summary>
    internal ReadOnlyMemory<byte> TiffBlock => _data;

    /// <summary>Gets the validated directory locations in the original bytes.</summary>
    internal ExifDirectoryOffsets DirectoryOffsets => _directories;

    /// <summary>Looks up a tag without copying its data.</summary>
    /// <param name="directory">The directory to search.</param>
    /// <param name="tag">The TIFF tag number.</param>
    /// <param name="cancellationToken">Cancels the tag search.</param>
    /// <param name="field">The field data when found.</param>
    /// <returns>Whether the tag is present.</returns>
    /// <exception cref="InvalidDataException">The field type or value range is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetTag(ExifDirectory directory, ushort tag, CancellationToken cancellationToken, out ExifField field) =>
        ExifTiff.TryGetTag(_data, _directories.GetOffset(directory), IsLittleEndian, tag, cancellationToken, out field);

    /// <summary>Gets the encoded bytes of a strip in an uncompressed thumbnail.</summary>
    /// <param name="index">The zero-based strip index.</param>
    /// <param name="cancellationToken">Cancels the strip lookup.</param>
    /// <returns>The strip data in its stored sample format.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The strip index is out of range.</exception>
    /// <exception cref="InvalidDataException">The strip points outside the Exif block or is empty.</exception>
    public ReadOnlyMemory<byte> GetThumbnailStrip(int index, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var length = _stripLengths.GetUnsignedValue(index);
        if (length == 0)
        {
            throw new InvalidDataException("The Exif thumbnail strip is empty.");
        }

        return ExifTiff.Slice(_data, _stripOffsets.GetUnsignedValue(index), length);
    }
}
