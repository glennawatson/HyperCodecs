// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes little-endian directory entries and values from TIFF 6.0 section 2.</summary>
internal static class ClassicTiffFields
{
    /// <summary>The size of a classic TIFF directory entry.</summary>
    internal const int EntryBytes = CountOffset + sizeof(ulong);

    /// <summary>The byte offset of the entry's value count.</summary>
    private const int CountOffset = sizeof(uint);

    /// <summary>The field type's bit offset in the first little-endian word.</summary>
    private const int TypeShift = 16;

    /// <summary>The inline value or file offset's bit position after the element count.</summary>
    private const int ValueShift = 32;

    /// <summary>Writes a baseline TIFF entry.</summary>
    /// <param name="entry">The writable directory starting at this entry.</param>
    /// <param name="tag">The TIFF field identifier.</param>
    /// <param name="type">The type of each field value.</param>
    /// <param name="count">The number of field values.</param>
    /// <param name="value">The packed inline value or file-relative offset.</param>
    /// <returns>The directory starting at the next entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Span<byte> WriteEntry(Span<byte> entry, TiffTag tag, TiffFieldType type, uint count, uint value) =>
        WriteEntry(entry, (ushort)tag, type, count, value);

    /// <summary>Writes a classic TIFF entry, including tags defined by TIFF-based formats.</summary>
    /// <param name="entry">The writable directory starting at this entry.</param>
    /// <param name="tag">The numeric field identifier.</param>
    /// <param name="type">The type of each field value.</param>
    /// <param name="count">The number of field values.</param>
    /// <param name="value">The packed inline value or file-relative offset.</param>
    /// <returns>The directory starting at the next entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Span<byte> WriteEntry(Span<byte> entry, ushort tag, TiffFieldType type, uint count, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(entry, tag | ((uint)type << TypeShift));
        BinaryPrimitives.WriteUInt64LittleEndian(entry[CountOffset..], count | ((ulong)value << ValueShift));
        return entry[EntryBytes..];
    }

    /// <summary>Writes a TIFF RATIONAL with a denominator of one.</summary>
    /// <param name="output">The writable value slot.</param>
    /// <param name="numerator">The integer resolution in the selected units.</param>
    internal static void WriteResolution(Span<byte> output, uint numerator)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(output, numerator);
        BinaryPrimitives.WriteUInt32LittleEndian(output[sizeof(uint)..], 1);
    }
}
