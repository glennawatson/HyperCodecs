// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Emf;

/// <summary>Checks record boundaries and reads little-endian EMF fields.</summary>
internal static class EmfRecord
{
    /// <summary>The combined length of the type and size fields.</summary>
    internal const int PrefixLength = 8;

    /// <summary>The fixed size of an end record without palette entries.</summary>
    private const int EndLength = 20;

    /// <summary>The offset of the palette count in the end record.</summary>
    private const int PaletteCountOffset = 8;

    /// <summary>The offset of the palette location in the end record.</summary>
    private const int PaletteOffsetOffset = 12;

    /// <summary>Reads the next record, preserving the span starting at its type field.</summary>
    /// <param name="source">The remaining metafile.</param>
    /// <returns>The complete record.</returns>
    /// <exception cref="InvalidDataException">The length is invalid or extends past the available bytes.</exception>
    internal static ReadOnlySpan<byte> Read(ReadOnlySpan<byte> source)
    {
        Require(source, PrefixLength);
        var length = UInt32(source, sizeof(uint));
        if (length < PrefixLength || length > source.Length || length % sizeof(uint) != 0)
        {
            throw new InvalidDataException("Invalid enhanced metafile record length.");
        }

        return source[..(int)length];
    }

    /// <summary>Checks the terminal length and optional palette range.</summary>
    /// <param name="record">The end record.</param>
    /// <exception cref="InvalidDataException">The terminal size or optional palette range is invalid.</exception>
    internal static void ValidateEnd(ReadOnlySpan<byte> record)
    {
        Require(record, EndLength);
        var count = UInt32(record, PaletteCountOffset);
        var offset = UInt32(record, PaletteOffsetOffset);
        var payloadEnd = record.Length - sizeof(uint);
        if (UInt32(record, payloadEnd) != record.Length || !PaletteFits(count, offset, payloadEnd))
        {
            throw new InvalidDataException("Invalid enhanced metafile end record.");
        }
    }

    /// <summary>Requires enough bytes for a record layout.</summary>
    /// <param name="source">The available record bytes.</param>
    /// <param name="minimumLength">The number of bytes needed.</param>
    /// <exception cref="InvalidDataException">The record is shorter than the requested length.</exception>
    internal static void Require(ReadOnlySpan<byte> source, int minimumLength)
    {
        if (source.Length < minimumLength)
        {
            throw new InvalidDataException("Truncated enhanced metafile record.");
        }
    }

    /// <summary>Reads a signed 32-bit field at a checked offset.</summary>
    /// <param name="source">The enclosing record.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The field value.</returns>
    internal static int Int32(ReadOnlySpan<byte> source, int offset) => unchecked((int)UInt32(source, offset));

    /// <summary>Reads an unsigned 32-bit field at a checked offset.</summary>
    /// <param name="source">The enclosing record.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The field value.</returns>
    internal static uint UInt32(ReadOnlySpan<byte> source, int offset)
    {
        Require(source, offset + sizeof(uint));
        return BinaryPrimitives.ReadUInt32LittleEndian(source[offset..]);
    }

    /// <summary>Reads a signed 16-bit field at a checked offset.</summary>
    /// <param name="source">The enclosing record.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The field value.</returns>
    internal static short Int16(ReadOnlySpan<byte> source, int offset) => unchecked((short)UInt16(source, offset));

    /// <summary>Reads an unsigned 16-bit field at a checked offset.</summary>
    /// <param name="source">The enclosing record.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The field value.</returns>
    internal static ushort UInt16(ReadOnlySpan<byte> source, int offset)
    {
        Require(source, offset + sizeof(ushort));
        return BinaryPrimitives.ReadUInt16LittleEndian(source[offset..]);
    }

    /// <summary>Reads a finite IEEE 754 single-precision field.</summary>
    /// <param name="source">The enclosing record.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The field as a floating-point value.</returns>
    /// <exception cref="InvalidDataException">The field contains a nonfinite value.</exception>
    internal static float Single(ReadOnlySpan<byte> source, int offset)
    {
        var value = BitConverter.Int32BitsToSingle(Int32(source, offset));
        return float.IsFinite(value)
            ? value
            : throw new InvalidDataException("Non-finite enhanced metafile transform.");
    }

    /// <summary>Checks the optional palette range without including the final length field.</summary>
    /// <param name="count">The palette entry count.</param>
    /// <param name="offset">The palette offset in the record.</param>
    /// <param name="payloadEnd">The offset of the trailing length field.</param>
    /// <returns>Whether all entries fit.</returns>
    private static bool PaletteFits(uint count, uint offset, int payloadEnd) =>
        count == 0 || (offset >= EndLength - sizeof(uint) && offset <= payloadEnd && count <= (payloadEnd - offset) / sizeof(uint));
}
