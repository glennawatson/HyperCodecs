// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Reads classic and 64-bit TIFF directories without interpreting image tags.</summary>
internal static class TiffDirectoryReader
{
    /// <summary>The classic header's length.</summary>
    internal const int ClassicHeaderSize = sizeof(ulong);

    /// <summary>The BigTIFF header's length.</summary>
    internal const int BigHeaderSize = 2 * sizeof(ulong);

    /// <summary>Width of a TIFF signature.</summary>
    private const int SignatureSize = sizeof(uint);

    /// <summary>The position of a field's value count after its tag and type.</summary>
    private const int FieldCountOffset = sizeof(uint);

    /// <summary>The maximum distinct tag count in a directory.</summary>
    private const ulong MaximumEntryCount = (ulong)ushort.MaxValue + 1;

    /// <summary>Gets the byte widths indexed by TIFF field type, with zero for unassigned types.</summary>
    private static ReadOnlySpan<byte> ElementSizes =>
    [
        0, sizeof(byte), sizeof(byte), sizeof(ushort), sizeof(uint), sizeof(ulong), sizeof(byte), sizeof(byte),
        sizeof(ushort), sizeof(uint), sizeof(ulong), sizeof(uint), sizeof(ulong), sizeof(uint), 0, 0,
        sizeof(ulong), sizeof(ulong), sizeof(ulong),
    ];

    /// <summary>Tests for a TIFF or BigTIFF signature in either byte order.</summary>
    /// <param name="source">The file's first bytes.</param>
    /// <returns>Whether the signature matches.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.StartsWith("II*\0"u8) || source.StartsWith("MM\0*"u8) || MatchesBigTiff(source);

    /// <summary>Tests for the BigTIFF version in either byte order.</summary>
    /// <param name="source">The file's first bytes.</param>
    /// <returns>Whether the signature is BigTIFF.</returns>
    internal static bool MatchesBigTiff(ReadOnlySpan<byte> source) =>
        source.StartsWith("II+\0"u8) || source.StartsWith("MM\0+"u8);

    /// <summary>Reads the header defined by TIFF 6.0 section 2 or the BigTIFF design.</summary>
    /// <param name="source">The encoded file or its header.</param>
    /// <returns>The file's directory format.</returns>
    /// <exception cref="InvalidDataException">The header is missing or malformed.</exception>
    internal static TiffDirectoryHeader ReadHeader(ReadOnlySpan<byte> source)
    {
        if (!Matches(source) || source.Length < ClassicHeaderSize)
        {
            throw new InvalidDataException("Invalid TIFF header.");
        }

        var header = new TiffDirectoryHeader(source[0] == (byte)'I', MatchesBigTiff(source), 0);
        return header.IsBigTiff
            ? ReadBigHeader(source, header)
            : header with { FirstDirectoryOffset = header.ReadOffset(source[SignatureSize..]) };
    }

    /// <summary>Counts the directories in the main page chain.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The number of pages.</returns>
    internal static int CountPages(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var header = ReadHeader(source);
        CheckFirstDirectory(header);
        return WalkPages(source, header, int.MaxValue, cancellationToken).PageCount;
    }

    /// <summary>Locates a directory by its zero-based page index.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="pageIndex">The zero-based index of the directory.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The selected directory.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index is outside the main directory chain.</exception>
    internal static TiffDirectory ReadPage(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        var header = ReadHeader(source);
        CheckFirstDirectory(header);
        if (pageIndex == 0)
        {
            return ReadDirectory(source, header, header.FirstDirectoryOffset, cancellationToken);
        }

        var (directory, pageCount) = WalkPages(source, header, pageIndex, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, pageCount);
        return directory;
    }

    /// <summary>Reads the entry count and rejects sizes impossible for a set of distinct 16-bit tags.</summary>
    /// <param name="source">Bytes starting at the directory's entry-count field.</param>
    /// <param name="header">The file's directory format.</param>
    /// <returns>The number of entries.</returns>
    /// <exception cref="InvalidDataException">The directory count is outside its permitted range.</exception>
    internal static int ReadEntryCount(ReadOnlySpan<byte> source, TiffDirectoryHeader header)
    {
        var count = header.IsBigTiff ? header.ReadUInt64(source) : header.ReadUInt16(source);
        return count is > 0 and <= MaximumEntryCount ? (int)count : throw new InvalidDataException("Invalid TIFF directory entry count.");
    }

    /// <summary>Reads a field's tag, value type, count and raw value word.</summary>
    /// <param name="entry">An entire directory entry.</param>
    /// <param name="header">The file's directory format.</param>
    /// <returns>The decoded field description.</returns>
    internal static TiffDirectoryEntry ReadEntry(ReadOnlySpan<byte> entry, TiffDirectoryHeader header) =>
        new(
            header.ReadUInt16(entry),
            (TiffFieldType)header.ReadUInt16(entry[sizeof(ushort)..]),
            header.ReadOffset(entry[FieldCountOffset..]),
            header.ReadOffset(entry[^header.OffsetSize..]));

    /// <summary>Reads a field inline or through its value offset under TIFF 6.0 section 2.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="entry">The encoded directory entry.</param>
    /// <param name="header">The file's directory format.</param>
    /// <param name="field">The decoded field description.</param>
    /// <returns>The value bytes in file order.</returns>
    internal static ReadOnlySpan<byte> ReadValues(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> entry,
        TiffDirectoryHeader header,
        TiffDirectoryEntry field)
    {
        var length = ValueLength(header, field);
        return length <= header.OffsetSize ? entry[^header.OffsetSize..][..length] : ReadRange(source, field.ValueOrOffset, length);
    }

    /// <summary>Calculates the field's byte length without narrowing an unchecked count.</summary>
    /// <param name="header">The file's directory format.</param>
    /// <param name="field">The decoded field description.</param>
    /// <returns>The number of stored bytes.</returns>
    /// <exception cref="InvalidDataException">The field type or length cannot be read.</exception>
    internal static int ValueLength(TiffDirectoryHeader header, TiffDirectoryEntry field)
    {
        var size = ElementSize(field.FieldType);
        if ((!header.IsBigTiff && field.FieldType >= TiffFieldType.Long8) || field.Count > (ulong)(int.MaxValue / size))
        {
            throw new InvalidDataException("Invalid TIFF field type or count.");
        }

        return (int)field.Count * size;
    }

    /// <summary>Reads an integral value at the start of the value bytes.</summary>
    /// <param name="source">Bytes starting at the value.</param>
    /// <param name="header">The file's directory format.</param>
    /// <param name="type">The unsigned integer field type.</param>
    /// <returns>The value with no loss of precision.</returns>
    /// <exception cref="InvalidDataException">The field is not an unsigned integer.</exception>
    internal static ulong ReadUnsigned(ReadOnlySpan<byte> source, TiffDirectoryHeader header, TiffFieldType type) => type switch
    {
        TiffFieldType.Byte => source[0],
        TiffFieldType.Short => header.ReadUInt16(source),
        TiffFieldType.Long or TiffFieldType.ImageFileDirectory => header.ReadUInt32(source),
        TiffFieldType.Long8 or TiffFieldType.ImageFileDirectory8 => header.ReadUInt64(source),
        _ => throw new InvalidDataException("Expected an unsigned TIFF integer."),
    };

    /// <summary>Gets the width of a single value of a directory field.</summary>
    /// <param name="type">The field's TIFF type.</param>
    /// <returns>The size in bytes.</returns>
    /// <exception cref="InvalidDataException">The field type is unknown.</exception>
    internal static int ElementSize(TiffFieldType type)
    {
        var sizes = ElementSizes;
        var index = (int)type;
        if ((uint)index >= (uint)sizes.Length || sizes[index] == 0)
        {
            throw new InvalidDataException("Unknown TIFF field type.");
        }

        return sizes[index];
    }

    /// <summary>Checks a 64-bit byte range against an in-memory file before narrowing it.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="offset">The file-relative offset.</param>
    /// <param name="length">The number of bytes in the range.</param>
    /// <returns>The requested bytes.</returns>
    /// <exception cref="InvalidDataException">The range extends beyond the file.</exception>
    internal static ReadOnlySpan<byte> ReadRange(ReadOnlySpan<byte> source, ulong offset, int length)
    {
        if (offset > (ulong)source.Length || (uint)length > (uint)(source.Length - (int)offset))
        {
            throw new InvalidDataException("TIFF data points outside the file.");
        }

        return source.Slice((int)offset, length);
    }

    /// <summary>Validates a directory's entire table and reads the next pointer after it.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="header">The directory format.</param>
    /// <param name="offset">The address of the entry-count field.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The directory's location, size and next pointer.</returns>
    /// <exception cref="InvalidDataException">The directory overlaps the header.</exception>
    internal static TiffDirectory ReadDirectory(
        ReadOnlySpan<byte> source,
        TiffDirectoryHeader header,
        ulong offset,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (offset < (ulong)(header.IsBigTiff ? BigHeaderSize : ClassicHeaderSize))
        {
            throw new InvalidDataException("The TIFF directory overlaps the header.");
        }

        var countBytes = ReadRange(source, offset, header.DirectoryCountSize);
        var count = ReadEntryCount(countBytes, header);
        var entriesOffset = (int)offset + header.DirectoryCountSize;
        var directoryLength = count * header.EntrySize;
        var table = ReadRange(source, (ulong)entriesOffset, directoryLength + header.OffsetSize);
        return new(header, entriesOffset, count, header.ReadOffset(table[directoryLength..]));
    }

    /// <summary>Validates the 64-bit offsets declared by the BigTIFF header.</summary>
    /// <param name="source">The header bytes.</param>
    /// <param name="header">The detected file format.</param>
    /// <returns>The header including the first directory pointer.</returns>
    /// <exception cref="InvalidDataException">The TIFF uses invalid offset or reserved fields.</exception>
    private static TiffDirectoryHeader ReadBigHeader(ReadOnlySpan<byte> source, TiffDirectoryHeader header)
    {
        const int ReservedOffset = SignatureSize + sizeof(ushort);
        if (source.Length < BigHeaderSize || header.ReadUInt16(source[SignatureSize..]) != sizeof(ulong)
            || header.ReadUInt16(source[ReservedOffset..]) != 0)
        {
            throw new InvalidDataException("Invalid BigTIFF header.");
        }

        return header with { FirstDirectoryOffset = header.ReadOffset(source[ClassicHeaderSize..]) };
    }

    /// <summary>Rejects a file that declares no first image directory.</summary>
    /// <param name="header">The parsed file header.</param>
    /// <exception cref="InvalidDataException">The main page chain is empty.</exception>
    private static void CheckFirstDirectory(TiffDirectoryHeader header)
    {
        if (header.FirstDirectoryOffset == 0)
        {
            throw new InvalidDataException("The TIFF has no image directory.");
        }
    }

    /// <summary>Visits each directory at most once, stopping at the requested page or end of the chain.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="header">The parsed file header.</param>
    /// <param name="pageIndex">The index at which to stop.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The final directory visited and the number of visited pages.</returns>
    /// <exception cref="InvalidDataException">The directory chain contains a cycle.</exception>
    private static PageWalk WalkPages(ReadOnlySpan<byte> source, TiffDirectoryHeader header, int pageIndex, CancellationToken cancellationToken)
    {
        var offset = header.FirstDirectoryOffset;
        TiffDirectory directory = default;
        HashSet<ulong>? visited = null;
        var pages = 0;
        while (offset != 0)
        {
            directory = ReadDirectory(source, header, offset, cancellationToken);
            pages++;
            if (pages > pageIndex || directory.NextOffset == 0)
            {
                break;
            }

            visited ??= [];
            _ = visited.Add(offset);
            offset = directory.NextOffset;
            if (visited.Contains(offset))
            {
                throw new InvalidDataException("The TIFF image directory chain contains a cycle.");
            }
        }

        return new(directory, pages);
    }

    /// <summary>The result of walking the main directory chain.</summary>
    /// <param name="Directory">The last directory visited.</param>
    /// <param name="PageCount">The number of directories visited.</param>
    private readonly record struct PageWalk(TiffDirectory Directory, int PageCount);
}
