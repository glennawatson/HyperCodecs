// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Images.Exif;

namespace HyperCodecs.Images;

/// <summary>A view of an Exif tag value in the original input.</summary>
[DebuggerDisplay("{Type}, count = {Count}")]
public readonly record struct ExifField
{
    /// <summary>Initializes a new instance of the <see cref="ExifField"/> struct.</summary>
    /// <param name="type">The tag's storage type.</param>
    /// <param name="count">The number of values.</param>
    /// <param name="data">The packed values in file byte order.</param>
    /// <param name="littleEndian">Whether multibyte values are little endian.</param>
    internal ExifField(ExifFieldType type, uint count, ReadOnlyMemory<byte> data, bool littleEndian)
    {
        Type = type;
        Count = count;
        Data = data;
        IsLittleEndian = littleEndian;
    }

    /// <summary>Gets the tag's storage type.</summary>
    public ExifFieldType Type { get; }

    /// <summary>Gets the number of values.</summary>
    public uint Count { get; }

    /// <summary>Gets the packed values in file byte order, without inline padding.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets a value indicating whether multibyte values are little endian.</summary>
    public bool IsLittleEndian { get; }

    /// <summary>Reads one BYTE, SHORT or LONG as an unsigned integer.</summary>
    /// <param name="index">The zero-based value index.</param>
    /// <returns>The unsigned value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the value array.</exception>
    /// <exception cref="InvalidOperationException">The field is not an unsigned integer.</exception>
    public uint GetUnsignedValue(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, Count, nameof(index));
        return Type switch
        {
            ExifFieldType.Byte => Data.Span[index],
            ExifFieldType.Short => ExifTiff.ReadShort(Data.Span[(index * sizeof(ushort))..], IsLittleEndian),
            ExifFieldType.Long => ExifTiff.ReadLong(Data.Span[(index * sizeof(uint))..], IsLittleEndian),
            _ => throw new InvalidOperationException("The Exif field is not an unsigned integer."),
        };
    }
}
