// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.TiffFax;

/// <summary>A bounds-checked view of a classic TIFF image file directory.</summary>
internal readonly ref struct TiffFaxDirectory
{
    /// <summary>The byte count of a classic directory entry.</summary>
    private const int EntryLength = 12;

    /// <summary>The field type's position in a directory entry.</summary>
    private const int TypePosition = 2;

    /// <summary>The element count's position in a directory entry.</summary>
    private const int CountPosition = 4;

    /// <summary>The inline value or offset's position in a directory entry.</summary>
    private const int ValuePosition = 8;

    /// <summary>The input and its byte order.</summary>
    private readonly TiffFaxInput _input;

    /// <summary>The packed entries excluding the entry count and next-directory pointer.</summary>
    private readonly ReadOnlySpan<byte> _entries;

    /// <summary>Initializes a new instance of the <see cref="TiffFaxDirectory"/> struct.</summary>
    /// <param name="input">The complete file.</param>
    /// <param name="offset">The absolute directory offset.</param>
    internal TiffFaxDirectory(TiffFaxInput input, uint offset)
    {
        _input = input;
        var count = input.ReadShort(input.ReadRange(offset, sizeof(ushort)));
        var size = count * EntryLength;
        var data = input.ReadRange(offset + sizeof(ushort), (uint)(size + sizeof(uint)));
        _entries = data[..size];
        NextOffset = input.ReadLong(data[size..]);
        ValidateEntryOrder();
    }

    /// <summary>Gets the offset of the next directory, or zero for the last page.</summary>
    internal uint NextOffset { get; }

    /// <summary>Gets a value indicating whether the directory fields are little-endian.</summary>
    internal bool IsLittleEndian => _input.IsLittleEndian;

    /// <summary>Checks whether an entry exists without interpreting its payload.</summary>
    /// <param name="tag">The tag to find.</param>
    /// <returns>True if the directory contains the tag.</returns>
    internal bool HasTag(TiffFaxTag tag) => !Find(tag).IsEmpty;

    /// <summary>Finds a scalar field of the expected type, or returns null for an absent tag.</summary>
    /// <param name="tag">The tag to find.</param>
    /// <param name="kind">The required TIFF field type.</param>
    /// <returns>The field value, or null when the tag is absent.</returns>
    /// <exception cref="InvalidDataException">The entry has an invalid type or count.</exception>
    internal uint? ReadScalar(TiffFaxTag tag, TiffFaxField kind)
    {
        var entry = Find(tag);
        if (entry.IsEmpty)
        {
            return null;
        }

        var actual = ReadType(entry);
        if (actual != kind && !(kind == TiffFaxField.ImageFileDirectory && actual == TiffFaxField.Long))
        {
            throw InvalidField(tag);
        }

        var bytes = ReadValues(entry, tag, 1, FieldSize(actual));
        return actual switch
        {
            TiffFaxField.Byte => bytes[0],
            TiffFaxField.Short => _input.ReadShort(bytes),
            _ => _input.ReadLong(bytes)
        };
    }

    /// <summary>Reads the unsigned integer values of a SHORT or LONG field.</summary>
    /// <param name="tag">The required tag.</param>
    /// <param name="count">The required element count.</param>
    /// <returns>The numeric values in file order.</returns>
    /// <exception cref="InvalidDataException">The entry is absent or has an invalid type or count.</exception>
    internal TiffFaxNumbers ReadNumbers(TiffFaxTag tag, uint count)
    {
        var entry = Find(tag);
        var type = ReadType(entry);
        var elementLength = type switch
        {
            TiffFaxField.Short => sizeof(ushort),
            TiffFaxField.Long => sizeof(uint),
            _ => throw InvalidField(tag)
        };

        return new(_input, ReadValues(entry, tag, count, elementLength), elementLength);
    }

    /// <summary>Reads the directory's optional rows-per-strip value.</summary>
    /// <returns>The number of rows in a full strip, or the TIFF default for one strip.</returns>
    internal uint ReadRowsPerStrip() => !HasTag(TiffFaxTag.RowsPerStrip)
        ? uint.MaxValue
        : ReadNumbers(TiffFaxTag.RowsPerStrip, 1).At(0);

    /// <summary>Reads a required nonzero rational resolution.</summary>
    /// <param name="tag">The horizontal or vertical resolution tag.</param>
    /// <returns>The samples per resolution unit.</returns>
    /// <exception cref="InvalidDataException">The resolution is absent or not a positive rational.</exception>
    internal double ReadResolution(TiffFaxTag tag)
    {
        var entry = Find(tag);
        if (ReadType(entry) != TiffFaxField.Rational)
        {
            throw InvalidField(tag);
        }

        var value = ReadValues(entry, tag, 1, sizeof(ulong));
        var numerator = _input.ReadLong(value);
        var denominator = _input.ReadLong(value[sizeof(uint)..]);
        if (numerator == 0 || denominator == 0)
        {
            throw InvalidField(tag);
        }

        return (double)numerator / denominator;
    }

    /// <summary>Validates the number and type of a pair of unsigned SHORT page numbers.</summary>
    /// <exception cref="InvalidDataException">A valid page number and total are missing.</exception>
    internal void ValidatePageNumber()
    {
        const int pageNumberCount = 2;
        var entry = Find(TiffFaxTag.PageNumber);
        if (ReadType(entry) != TiffFaxField.Short)
        {
            throw InvalidField(TiffFaxTag.PageNumber);
        }

        var values = ReadValues(entry, TiffFaxTag.PageNumber, pageNumberCount, sizeof(ushort));
        var total = _input.ReadShort(values[sizeof(ushort)..]);
        if (total != 0 && _input.ReadShort(values) >= total)
        {
            throw InvalidField(TiffFaxTag.PageNumber);
        }
    }

    /// <summary>Checks that the compressed byte range of a strip is present.</summary>
    /// <param name="offset">The absolute start of the strip.</param>
    /// <param name="count">The encoded strip byte count.</param>
    /// <exception cref="InvalidDataException">The strip is empty or lies outside the file.</exception>
    internal void ValidateStrip(uint offset, uint count)
    {
        if (count == 0)
        {
            throw InvalidField(TiffFaxTag.StripByteCounts);
        }

        _ = _input.ReadRange(offset, count);
    }

    /// <summary>Returns the storage width of a scalar field type.</summary>
    /// <param name="field">The validated scalar TIFF type.</param>
    /// <returns>The encoded byte count.</returns>
    private static int FieldSize(TiffFaxField field) => field switch
    {
        TiffFaxField.Byte => sizeof(byte),
        TiffFaxField.Short => sizeof(ushort),
        _ => sizeof(uint)
    };

    /// <summary>Names an invalid or missing fax field in the error.</summary>
    /// <param name="tag">The invalid field's tag.</param>
    /// <returns>The field error.</returns>
    private static InvalidDataException InvalidField(TiffFaxTag tag) => new($"Invalid or missing TIFF-FX {tag} field.");

    /// <summary>Requires each tag to occur once in ascending order.</summary>
    /// <exception cref="InvalidDataException">The entries are not strictly ordered by tag.</exception>
    private void ValidateEntryOrder()
    {
        ushort previous = 0;
        for (var index = 0; index < _entries.Length; index += EntryLength)
        {
            var tag = _input.ReadShort(_entries[index..]);
            if (tag <= previous)
            {
                throw new InvalidDataException("TIFF-FX directory tags must be unique and sorted.");
            }

            previous = tag;
        }
    }

    /// <summary>Identifies the field type without reading its payload.</summary>
    /// <param name="entry">The complete fixed-length entry, or an empty span.</param>
    /// <returns>The stored type, or zero if the entry is absent.</returns>
    private TiffFaxField ReadType(ReadOnlySpan<byte> entry) => entry.IsEmpty
        ? 0
        : (TiffFaxField)_input.ReadShort(entry[TypePosition..]);

    /// <summary>Resolves the values either in the entry or at an absolute offset.</summary>
    /// <param name="entry">The complete fixed-length entry.</param>
    /// <param name="tag">The tag to report for invalid data.</param>
    /// <param name="count">The expected element count.</param>
    /// <param name="elementLength">The encoded width of one element.</param>
    /// <returns>The complete value bytes in file order.</returns>
    /// <exception cref="InvalidDataException">The count or range is invalid.</exception>
    private ReadOnlySpan<byte> ReadValues(ReadOnlySpan<byte> entry, TiffFaxTag tag, uint count, int elementLength)
    {
        if (_input.ReadLong(entry[CountPosition..]) != count)
        {
            throw InvalidField(tag);
        }

        var length = (ulong)count * (uint)elementLength;
        return length <= sizeof(uint)
            ? entry.Slice(ValuePosition, (int)length)
            : _input.ReadRange(_input.ReadLong(entry[ValuePosition..]), length);
    }

    /// <summary>Locates an entry in the sorted directory.</summary>
    /// <param name="tag">The tag to find.</param>
    /// <returns>The complete fixed-length entry, or an empty span.</returns>
    private ReadOnlySpan<byte> Find(TiffFaxTag tag)
    {
        // Classic TIFF requires entries to be sorted by tag number.
        const int midpointDivisor = 2;
        var low = 0;
        var high = (_entries.Length / EntryLength) - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) / midpointDivisor);
            var entry = _entries.Slice(middle * EntryLength, EntryLength);
            var current = (TiffFaxTag)_input.ReadShort(entry);
            if (current == tag)
            {
                return entry;
            }

            if (current < tag)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return default;
    }
}
