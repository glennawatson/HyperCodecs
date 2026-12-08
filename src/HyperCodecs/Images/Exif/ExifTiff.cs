// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Exif;

/// <summary>Reads bounded fields from the classic TIFF structure used in Exif.</summary>
internal static class ExifTiff
{
    /// <summary>The length of a classic TIFF header.</summary>
    internal const int HeaderLength = 8;

    /// <summary>The TIFF identifier in header byte order.</summary>
    internal const ushort ClassicTiff = 42;

    /// <summary>The offset of the first directory pointer in the header.</summary>
    internal const int PrimaryPointerOffset = 4;

    /// <summary>The length of one image file directory field descriptor.</summary>
    internal const int EntryLength = 12;

    /// <summary>The offset of a field's value count.</summary>
    private const int CountOffset = 4;

    /// <summary>The offset of the inline value or value pointer.</summary>
    private const int ValueOffset = 8;

    /// <summary>The number of bytes reserved for an inline value.</summary>
    private const int ValueLength = sizeof(uint);

    /// <summary>Reads an unsigned 16-bit value in file byte order.</summary>
    /// <param name="data">The value bytes.</param>
    /// <param name="littleEndian">Whether the file is little endian.</param>
    /// <returns>The unsigned value.</returns>
    internal static ushort ReadShort(ReadOnlySpan<byte> data, bool littleEndian) =>
        littleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);

    /// <summary>Reads an unsigned 32-bit value in file byte order.</summary>
    /// <param name="data">The value bytes.</param>
    /// <param name="littleEndian">Whether the file is little endian.</param>
    /// <returns>The unsigned value.</returns>
    internal static uint ReadLong(ReadOnlySpan<byte> data, bool littleEndian) =>
        littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);

    /// <summary>Checks a block range before converting its unsigned offsets to indexes.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="offset">The offset from the start of the TIFF header.</param>
    /// <param name="length">The byte length.</param>
    /// <returns>The part of the TIFF block at the given offset.</returns>
    /// <exception cref="InvalidDataException">The range is outside the TIFF payload.</exception>
    internal static ReadOnlyMemory<byte> Slice(ReadOnlyMemory<byte> data, uint offset, ulong length)
    {
        if (offset < HeaderLength || offset > data.Length || length > (ulong)data.Length - offset)
        {
            throw new InvalidDataException("An Exif range is outside the TIFF block.");
        }

        return data.Slice((int)offset, (int)length);
    }

    /// <summary>Reads the complete directory and its trailing next-directory pointer.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="offset">The offset of the directory.</param>
    /// <param name="littleEndian">Whether the file is little endian.</param>
    /// <returns>The directory entries, followed by the next offset.</returns>
    internal static ReadOnlyMemory<byte> ReadDirectory(ReadOnlyMemory<byte> data, uint offset, bool littleEndian)
    {
        var length = ReadShort(Slice(data, offset, sizeof(ushort)).Span, littleEndian) * EntryLength;
        return Slice(data, offset + sizeof(ushort), (uint)length + sizeof(uint));
    }

    /// <summary>Finds and bounds a tag value in the given directory.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="offset">The offset of the directory, or zero if absent.</param>
    /// <param name="littleEndian">Whether the file is little endian.</param>
    /// <param name="tag">The TIFF tag identifier.</param>
    /// <param name="cancellationToken">Cancels the tag search.</param>
    /// <param name="value">The field, if found.</param>
    /// <returns>Whether the tag was found.</returns>
    internal static bool TryGetTag(ReadOnlyMemory<byte> data, uint offset, bool littleEndian, ushort tag, CancellationToken cancellationToken, out ExifField value)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (offset != 0)
        {
            var entries = ReadDirectory(data, offset, littleEndian)[..^sizeof(uint)];
            for (var index = 0; index < entries.Length; index += EntryLength)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = entries.Slice(index, EntryLength);
                if (ReadShort(entry.Span, littleEndian) != tag)
                {
                    continue;
                }

                value = ReadField(data, entry, littleEndian);
                return true;
            }
        }

        value = default;
        return false;
    }

    /// <summary>Reads the field's inline or indirect data.</summary>
    /// <param name="data">The TIFF block.</param>
    /// <param name="entry">The field descriptor.</param>
    /// <param name="littleEndian">Whether the file is little endian.</param>
    /// <returns>The field and its bounded data.</returns>
    private static ExifField ReadField(ReadOnlyMemory<byte> data, ReadOnlyMemory<byte> entry, bool littleEndian)
    {
        var type = (ExifFieldType)ReadShort(entry.Span[sizeof(ushort)..], littleEndian);
        var count = ReadLong(entry.Span[CountOffset..], littleEndian);
        var value = entry[ValueOffset..];
        var bytes = (ulong)count * GetElementLength(type);
        return new(type, count, bytes <= ValueLength ? value[..(int)bytes] : Slice(data, ReadLong(value.Span, littleEndian), bytes), littleEndian);
    }

    /// <summary>Reads the encoded size of a single field value.</summary>
    /// <param name="type">The TIFF field type.</param>
    /// <returns>The number of bytes per value.</returns>
    /// <exception cref="InvalidDataException">The field type is unknown.</exception>
    private static uint GetElementLength(ExifFieldType type) => type switch
    {
        ExifFieldType.Byte or ExifFieldType.Ascii or ExifFieldType.Undefined or ExifFieldType.SignedByte => sizeof(byte),
        ExifFieldType.Short or ExifFieldType.SignedShort => sizeof(ushort),
        ExifFieldType.Long or ExifFieldType.SignedLong or ExifFieldType.Float => sizeof(uint),
        ExifFieldType.Rational or ExifFieldType.SignedRational or ExifFieldType.Double => sizeof(ulong),
        _ => throw new InvalidDataException("Unknown Exif field type."),
    };
}
