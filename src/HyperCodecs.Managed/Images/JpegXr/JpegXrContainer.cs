// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegXr;

/// <summary>The first image directory in the JPEG XR file format defined by T.832 Annex A.</summary>
internal static class JpegXrContainer
{
    /// <summary>The byte after the three-byte signature.</summary>
    private const int VersionOffset = 3;

    /// <summary>The start of the first directory pointer in the file header.</summary>
    private const int DirectoryOffset = 4;

    /// <summary>The fixed header length, including the directory pointer.</summary>
    private const int HeaderBytes = 8;

    /// <summary>The size of a tag, type, count and value entry.</summary>
    private const int EntryBytes = 12;

    /// <summary>The start of the inline value or its pointer in an entry.</summary>
    private const int FieldValueOffset = 8;

    /// <summary>The length of the pixel format identifier.</summary>
    private const int PixelFormatBytes = 16;

    /// <summary>The signature byte that distinguishes a JPEG XR file from other little-endian directories.</summary>
    private const byte ContainerMarker = 0xBC;

    /// <summary>The directory type for single-byte elements.</summary>
    private const ushort ByteField = 1;

    /// <summary>The directory type for unsigned 16-bit elements.</summary>
    private const ushort ShortField = 3;

    /// <summary>The directory type for unsigned 32-bit elements.</summary>
    private const ushort LongField = 4;

    /// <summary>The mandatory pixel format tag.</summary>
    private const ushort PixelFormatTag = 0xBC01;

    /// <summary>The tag that overrides display orientation in the codestream.</summary>
    private const ushort OrientationTag = 0xBC02;

    /// <summary>The stored image width tag, before orientation.</summary>
    private const ushort WidthTag = 0xBC80;

    /// <summary>The stored image height tag, before orientation.</summary>
    private const ushort HeightTag = 0xBC81;

    /// <summary>The pointer to the primary codestream.</summary>
    private const ushort ImageOffsetTag = 0xBCC0;

    /// <summary>The primary codestream's length tag.</summary>
    private const ushort ImageLengthTag = 0xBCC1;

    /// <summary>The pointer to the optional separate alpha codestream.</summary>
    private const ushort AlphaOffsetTag = 0xBCC2;

    /// <summary>The separate alpha codestream's length tag.</summary>
    private const ushort AlphaLengthTag = 0xBCC3;

    /// <summary>Checks for the JPEG XR file signature, independently of the file version.</summary>
    /// <param name="source">The encoded image bytes.</param>
    /// <returns>Whether the first three bytes identify the file format.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= VersionOffset && source.StartsWith("II"u8) && source[VersionOffset - 1] == ContainerMarker;

    /// <summary>Locates the first image and checks the declared primary and alpha stream ranges.</summary>
    /// <param name="source">The complete wrapped image file.</param>
    /// <param name="cancellationToken">Cancels directory traversal.</param>
    /// <returns>The image's byte range and display configuration.</returns>
    /// <exception cref="InvalidDataException">The file header or directory is incomplete or invalid.</exception>
    /// <exception cref="NotSupportedException">The file version is unsupported.</exception>
    internal static JpegXrLocation Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (source.Length < HeaderBytes)
        {
            throw new InvalidDataException("The JPEG XR file header is truncated.");
        }

        if (source[VersionOffset] != 1)
        {
            throw new NotSupportedException("The JPEG XR file version is not supported.");
        }

        var entries = GetEntries(source);
        var fields = ReadFields(source, entries, cancellationToken);
        var size = new ImageSize(Dimension(fields.Width), Dimension(fields.Height));
        var imageLength = GetStreamLength(source, fields.Image);
        var alphaLength = fields.Alpha == default ? 0 : GetStreamLength(source, fields.Alpha);
        var orientation = fields.Orientation <= (uint)JpegXrOrientation.RotateBoth ? (JpegXrOrientation)fields.Orientation : JpegXrOrientation.Identity;
        return new(size, orientation, (int)fields.Image.Offset.GetValueOrDefault(), imageLength, alphaLength, fields.PixelFormat);
    }

    /// <summary>Returns only the fixed-length entries in the first directory.</summary>
    /// <param name="source">The wrapped image file.</param>
    /// <returns>The entries, excluding their count and the next-directory pointer.</returns>
    /// <exception cref="InvalidDataException">The first directory is missing or truncated.</exception>
    private static ReadOnlySpan<byte> GetEntries(ReadOnlySpan<byte> source)
    {
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(source[DirectoryOffset..]);
        const int directoryOverhead = sizeof(ushort) + sizeof(uint);
        if (offset < HeaderBytes || offset > source.Length - directoryOverhead || (offset & 1) != 0)
        {
            throw new InvalidDataException("The JPEG XR image directory offset is invalid.");
        }

        var directory = source[(int)offset..];
        var entryCount = BinaryPrimitives.ReadUInt16LittleEndian(directory);
        var length = entryCount * EntryBytes;
        if (entryCount == 0 || length > directory.Length - directoryOverhead)
        {
            throw new InvalidDataException("The JPEG XR image directory is empty or truncated.");
        }

        return directory.Slice(sizeof(ushort), length);
    }

    /// <summary>Collects known tags from an ordered directory, ignoring optional metadata.</summary>
    /// <param name="source">The wrapped image file used to resolve pointers.</param>
    /// <param name="entries">The validated span of fixed-length entries.</param>
    /// <param name="cancellationToken">Cancels tag scanning.</param>
    /// <returns>The first image's known fields.</returns>
    /// <exception cref="InvalidDataException">Tags are missing, repeated, or out of order.</exception>
    private static DirectoryFields ReadFields(ReadOnlySpan<byte> source, ReadOnlySpan<byte> entries, CancellationToken cancellationToken)
    {
        var fields = default(DirectoryFields);
        ushort previousTag = 0;
        for (var offset = 0; offset < entries.Length; offset += EntryBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = entries.Slice(offset, EntryBytes);
            var tag = BinaryPrimitives.ReadUInt16LittleEndian(entry);
            if (tag <= previousTag)
            {
                throw new InvalidDataException("The JPEG XR directory tags are out of order or repeated.");
            }

            previousTag = tag;
            fields = ReadField(source, entry, tag, fields);
        }

        if (fields.PixelFormat == Guid.Empty)
        {
            throw new InvalidDataException("Required JPEG XR image directory fields are missing.");
        }

        return fields;
    }

    /// <summary>Updates the image state for a recognized tag.</summary>
    /// <param name="source">The wrapped image file used to resolve pointers.</param>
    /// <param name="entry">One complete directory entry.</param>
    /// <param name="tag">The decoded tag identifier.</param>
    /// <param name="fields">The accumulated fields.</param>
    /// <returns>The updated fields; unknown tags leave the state unchanged.</returns>
    private static DirectoryFields ReadField(ReadOnlySpan<byte> source, ReadOnlySpan<byte> entry, ushort tag, in DirectoryFields fields) => tag switch
    {
        PixelFormatTag => fields with { PixelFormat = ReadPixelFormat(source, entry) },
        OrientationTag => fields with { Orientation = ReadScalar(entry) },
        WidthTag => fields with { Width = ReadScalar(entry) },
        HeightTag => fields with { Height = ReadScalar(entry) },
        ImageOffsetTag => fields with { Image = fields.Image with { Offset = ReadScalar(entry) } },
        ImageLengthTag => fields with { Image = fields.Image with { Length = ReadScalar(entry) } },
        AlphaOffsetTag => fields with { Alpha = fields.Alpha with { Offset = ReadScalar(entry) } },
        AlphaLengthTag => fields with { Alpha = fields.Alpha with { Length = ReadScalar(entry) } },
        _ => fields,
    };

    /// <summary>Reads the fixed-width pixel format identifier from its out-of-line address.</summary>
    /// <param name="source">The wrapped image file.</param>
    /// <param name="entry">The pixel format directory entry.</param>
    /// <returns>The identifier of the encoded channel layout.</returns>
    /// <exception cref="InvalidDataException">The field type, length, or address is invalid.</exception>
    private static Guid ReadPixelFormat(ReadOnlySpan<byte> source, ReadOnlySpan<byte> entry)
    {
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[FieldValueOffset..]);
        if (ReadType(entry) != ByteField || ReadCount(entry) != PixelFormatBytes
            || offset < HeaderBytes || offset > source.Length - PixelFormatBytes)
        {
            throw new InvalidDataException("The JPEG XR pixel format has an invalid type, count or offset.");
        }

        return new(source.Slice((int)offset, PixelFormatBytes));
    }

    /// <summary>Reads the one unsigned element stored directly in a scalar entry.</summary>
    /// <param name="entry">The scalar directory entry.</param>
    /// <returns>The scalar value regardless of its stored width.</returns>
    /// <exception cref="InvalidDataException">The entry does not hold a single unsigned element.</exception>
    private static uint ReadScalar(ReadOnlySpan<byte> entry)
    {
        if (ReadCount(entry) != 1)
        {
            throw new InvalidDataException("A JPEG XR image directory scalar has an invalid element count.");
        }

        var value = entry[FieldValueOffset..];
        return ReadType(entry) switch
        {
            ByteField => value[0],
            ShortField => BinaryPrimitives.ReadUInt16LittleEndian(value),
            LongField => BinaryPrimitives.ReadUInt32LittleEndian(value),
            _ => throw new InvalidDataException("A JPEG XR image directory scalar has an invalid field type."),
        };
    }

    /// <summary>Reads the element type after the entry's tag.</summary>
    /// <param name="entry">One complete directory entry.</param>
    /// <returns>The element type identifier.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort ReadType(ReadOnlySpan<byte> entry) => BinaryPrimitives.ReadUInt16LittleEndian(entry[sizeof(ushort)..]);

    /// <summary>Reads the element count, independent of the element width.</summary>
    /// <param name="entry">One complete directory entry.</param>
    /// <returns>The number of values named by the entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadCount(ReadOnlySpan<byte> entry) => BinaryPrimitives.ReadUInt32LittleEndian(entry[sizeof(uint)..]);

    /// <summary>Validates one stored size before narrowing it.</summary>
    /// <param name="value">The unsigned dimension from the directory.</param>
    /// <returns>A positive dimension in pixels.</returns>
    /// <exception cref="InvalidDataException">The dimension is zero or exceeds the signed range.</exception>
    private static int Dimension(uint value) => value is > 0 and <= int.MaxValue
        ? (int)value
        : throw new InvalidDataException("A JPEG XR image dimension is invalid.");

    /// <summary>Determines the bounded codestream length from a directory's paired fields.</summary>
    /// <param name="source">The wrapped image file.</param>
    /// <param name="stream">The directory's offset and count.</param>
    /// <returns>The number of codestream bytes within the file.</returns>
    /// <exception cref="InvalidDataException">Either field is missing or the codestream is outside the file.</exception>
    private static int GetStreamLength(ReadOnlySpan<byte> source, StreamFields stream)
    {
        var (streamOffset, streamLength) = stream;
        if (streamOffset is not { } offset || streamLength is not { } length
            || offset < HeaderBytes || offset >= source.Length || length > source.Length - (int)offset)
        {
            throw new InvalidDataException("A JPEG XR codestream is outside the file.");
        }

        // Annex A permits a zero byte count to stand for the remainder of the file.
        return length == 0 ? source.Length - (int)offset : (int)length;
    }

    /// <summary>The accumulated fields of an image directory before validation.</summary>
    /// <param name="Width">The stored width, zero until found.</param>
    /// <param name="Height">The stored height, zero until found.</param>
    /// <param name="Orientation">The optional display transform identifier.</param>
    /// <param name="Image">The primary image offset and length.</param>
    /// <param name="Alpha">The optional alpha offset and length.</param>
    /// <param name="PixelFormat">The identifier of the encoded channel layout.</param>
    private readonly record struct DirectoryFields(
        uint Width,
        uint Height,
        uint Orientation,
        StreamFields Image,
        StreamFields Alpha,
        Guid PixelFormat);

    /// <summary>The paired tags that locate a codestream in its container.</summary>
    /// <param name="Offset">The byte offset, or null when the tag is absent.</param>
    /// <param name="Length">The byte count, or null when the tag is absent.</param>
    private readonly record struct StreamFields(uint? Offset, uint? Length);
}
