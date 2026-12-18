// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Reads the page fields required by the pixel decoder.</summary>
/// <param name="source">The TIFF file.</param>
/// <param name="directory">The selected page's image file directory.</param>
/// <param name="cancellationToken">Cancels field discovery.</param>
internal readonly ref struct TiffPageFields(ReadOnlySpan<byte> source, TiffDirectory directory, CancellationToken cancellationToken)
{
    /// <summary>The complete input for accessing inline and out-of-line fields.</summary>
    private readonly ReadOnlySpan<byte> _source = source;

    /// <summary>Gets the TIFF byte order and entry sizes.</summary>
    internal TiffDirectoryHeader Header => directory.Header;

    /// <summary>Reads the dimensions without parsing the compression or sample layout.</summary>
    /// <returns>The stored page dimensions.</returns>
    internal ImageSize GetSize() => new(PositiveDimension(TiffTag.Width), PositiveDimension(TiffTag.Height));

    /// <summary>Reads a single unsigned field value, or its default when absent.</summary>
    /// <param name="tag">The field tag.</param>
    /// <param name="defaultValue">The value when the directory omits the field.</param>
    /// <returns>The unsigned field value.</returns>
    /// <exception cref="InvalidDataException">The field is not a scalar or does not fit in 32 bits.</exception>
    internal uint Scalar(TiffTag tag, uint defaultValue)
    {
        var field = Integers(tag);
        if (field.Count == 0)
        {
            return defaultValue;
        }

        var value = field.Get(0);
        if (field.Count != 1 || value > uint.MaxValue)
        {
            throw new InvalidDataException("A TIFF scalar field has the wrong shape or range.");
        }

        return (uint)value;
    }

    /// <summary>Reads a checked array of unsigned integer values.</summary>
    /// <param name="tag">The field tag.</param>
    /// <returns>The encoded values, or an empty view when absent.</returns>
    /// <exception cref="InvalidDataException">The field is not an unsigned integer array.</exception>
    internal TiffIntegerField Integers(TiffTag tag)
    {
        var entry = Find(tag);
        if (entry.IsEmpty)
        {
            return default;
        }

        var field = TiffDirectoryReader.ReadEntry(entry, directory.Header);
        if (field.Count == 0 || field.FieldType is not (TiffFieldType.Byte or TiffFieldType.Short or TiffFieldType.Long or TiffFieldType.Long8))
        {
            throw new InvalidDataException("A TIFF integer field has an invalid type or value count.");
        }

        return new(TiffDirectoryReader.ReadValues(_source, entry, directory.Header, field), field.FieldType, TiffDirectoryReader.ElementSize(field.FieldType), directory.Header);
    }

    /// <summary>Reads a field whose values the decoder must interpret without integer expansion.</summary>
    /// <param name="tag">The field tag.</param>
    /// <param name="type">The required TIFF field type.</param>
    /// <returns>The encoded field payload, or an empty span when the field is absent.</returns>
    /// <exception cref="InvalidDataException">The field has an unexpected type or contains no values.</exception>
    internal ReadOnlySpan<byte> RawValues(TiffTag tag, TiffFieldType type)
    {
        var entry = Find(tag);
        if (entry.IsEmpty)
        {
            return [];
        }

        var field = TiffDirectoryReader.ReadEntry(entry, Header);
        if (field.FieldType != type || field.Count == 0)
        {
            throw new InvalidDataException("A TIFF field has the wrong type or contains no values.");
        }

        return TiffDirectoryReader.ReadValues(_source, entry, Header, field);
    }

    /// <summary>Finds the first directory entry with the requested tag.</summary>
    /// <param name="tag">The field tag.</param>
    /// <returns>The entry bytes, or an empty span.</returns>
    private ReadOnlySpan<byte> Find(TiffTag tag)
    {
        var entrySize = directory.Header.EntrySize;
        var entries = _source.Slice(directory.EntriesOffset, directory.EntryCount * entrySize);
        while (!entries.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (directory.Header.ReadUInt16(entries) == (ushort)tag)
            {
                return entries[..entrySize];
            }

            entries = entries[entrySize..];
        }

        return [];
    }

    /// <summary>Reads a required dimension in the supported output range.</summary>
    /// <param name="tag">The width or height tag.</param>
    /// <returns>The number of columns or rows.</returns>
    /// <exception cref="InvalidDataException">The dimension is zero or too large.</exception>
    private int PositiveDimension(TiffTag tag)
    {
        var value = Scalar(tag, 0);
        return value is > 0 and <= int.MaxValue
            ? (int)value
            : throw new InvalidDataException("The TIFF page dimensions are missing or out of range.");
    }
}
