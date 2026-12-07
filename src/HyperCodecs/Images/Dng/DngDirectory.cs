// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images.Dng;

/// <summary>Looks up Digital Negative tags in a checked TIFF directory.</summary>
internal readonly ref struct DngDirectory
{
    /// <summary>The checked sequence of directory entries.</summary>
    private readonly ReadOnlySpan<byte> _entries;

    /// <summary>Initializes a new instance of the <see cref="DngDirectory"/> struct.</summary>
    /// <param name="source">The complete encoded file.</param>
    /// <param name="header">The TIFF byte order and field widths.</param>
    /// <param name="offset">The file-relative address of the directory's entry count.</param>
    /// <param name="cancellationToken">Cancels directory parsing.</param>
    /// <exception cref="InvalidDataException">The directory points into the file header or is malformed.</exception>
    internal DngDirectory(ReadOnlySpan<byte> source, TiffDirectoryHeader header, ulong offset, CancellationToken cancellationToken)
    {
        var minimum = header.IsBigTiff ? TiffDirectoryReader.BigHeaderSize : TiffDirectoryReader.ClassicHeaderSize;
        if (offset < (uint)minimum)
        {
            throw new InvalidDataException("Invalid Digital Negative directory offset.");
        }

        var directory = TiffDirectoryReader.ReadDirectory(source, header, offset, cancellationToken);
        Header = header;
        Offset = offset;
        Source = source;
        NextOffset = directory.NextOffset;
        _entries = source.Slice(directory.EntriesOffset, directory.EntryCount * header.EntrySize);
    }

    /// <summary>Gets the TIFF byte order and field layout.</summary>
    internal TiffDirectoryHeader Header { get; }

    /// <summary>Gets this directory's file-relative offset.</summary>
    internal ulong Offset { get; }

    /// <summary>Gets the encoded file.</summary>
    internal ReadOnlySpan<byte> Source { get; }

    /// <summary>Gets the next main-chain directory offset, or zero.</summary>
    internal ulong NextOffset { get; }

    /// <summary>Finds a tag by number in the sorted TIFF directory.</summary>
    /// <param name="tag">The TIFF or DNG tag identifier.</param>
    /// <returns>The field, or a default field with zero elements when the tag is absent.</returns>
    internal DngField Find(ushort tag)
    {
        const int HalfDivisor = 2;
        var entrySize = Header.EntrySize;
        var lower = 0;
        var upper = (_entries.Length / entrySize) - 1;
        while (lower <= upper)
        {
            var middle = lower + ((upper - lower) / HalfDivisor);
            var entry = _entries.Slice(middle * entrySize, entrySize);
            var entryTag = Header.ReadUInt16(entry);
            if (entryTag == tag)
            {
                return ReadField(entry);
            }

            if (entryTag < tag)
            {
                lower = middle + 1;
            }
            else
            {
                upper = middle - 1;
            }
        }

        return default;
    }

    /// <summary>Reads a scalar tag or uses a default when it is absent.</summary>
    /// <param name="tag">The TIFF or DNG tag identifier.</param>
    /// <param name="defaultValue">The fallback for a missing tag.</param>
    /// <returns>The unsigned field value or the fallback.</returns>
    /// <exception cref="InvalidDataException">The field is not a single unsigned value.</exception>
    internal ulong ReadScalar(ushort tag, ulong defaultValue)
    {
        var field = Find(tag);
        if (field.Count == 0)
        {
            return defaultValue;
        }

        return field.Count == 1 ? field.ReadUnsigned(0) : throw new InvalidDataException("Expected a scalar Digital Negative field.");
    }

    /// <summary>Reads a positive scalar that fits in a managed span.</summary>
    /// <param name="tag">The dimension tag.</param>
    /// <param name="defaultValue">The fallback when the tag is absent; zero requires a value.</param>
    /// <returns>The positive dimension in pixels or samples.</returns>
    /// <exception cref="InvalidDataException">The dimension is zero or too large.</exception>
    internal int ReadPositive(ushort tag, int defaultValue)
    {
        var value = ReadScalar(tag, (uint)defaultValue);
        return value is > 0 and <= int.MaxValue ? (int)value : throw new InvalidDataException("Invalid Digital Negative dimension.");
    }

    /// <summary>Reads a field's inline or indirect value bytes.</summary>
    /// <param name="entry">One checked directory entry, including its value slot.</param>
    /// <returns>The field with its checked value bytes.</returns>
    /// <exception cref="InvalidDataException">The field has no elements or its value lies outside the file.</exception>
    private DngField ReadField(ReadOnlySpan<byte> entry)
    {
        var field = TiffDirectoryReader.ReadEntry(entry, Header);
        var values = TiffDirectoryReader.ReadValues(Source, entry, Header, field);
        if (field.Count == 0)
        {
            throw new InvalidDataException("Invalid Digital Negative field count.");
        }

        return new(field.FieldType, (int)field.Count, values, Header);
    }
}
