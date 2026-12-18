// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Buffers.Text;

namespace HyperCodecs.Images.Fits;

/// <summary>Describes a scalar or variable-length field in a binary table row.</summary>
/// <param name="Offset">The byte offset in its fixed-size row.</param>
/// <param name="Width">The field width, or zero when the column is absent.</param>
/// <param name="Element">The type letter of one value.</param>
/// <param name="Variable">Whether the column holds a heap descriptor.</param>
internal readonly record struct FitsTileColumn(int Offset, int Width, byte Element, bool Variable)
{
    /// <summary>Gets the eight-byte P descriptor width.</summary>
    internal const int ShortWidth = sizeof(int) + sizeof(int);

    /// <summary>Gets the sixteen-byte Q descriptor width.</summary>
    private const int LongWidth = sizeof(long) + sizeof(long);

    /// <summary>Reads a TFORM field and advances the fixed row offset.</summary>
    /// <param name="form">The ASCII TFORM value.</param>
    /// <param name="offset">The current row offset.</param>
    /// <param name="rowBytes">The declared row length.</param>
    /// <returns>The field for a single value, or an empty descriptor for repeated fields.</returns>
    /// <exception cref="InvalidDataException">The descriptor does not fit its table row.</exception>
    internal static FitsTileColumn Parse(ReadOnlySpan<byte> form, ref int offset, int rowBytes)
    {
        var count = ReadRepeat(ref form);
        if (form.IsEmpty)
        {
            throw new InvalidDataException("FITS TFORM has no data type.");
        }

        var kind = form[0];
        var variable = kind is (byte)'P' or (byte)'Q';
        var bits = kind == 'X';
        const int ByteBits = 8;
        var unit = UnitBytes(kind);
        var length = bits ? ((long)count + ByteBits - 1) / ByteBits : (long)count * unit;
        if (length > rowBytes - offset || (variable && form.Length <= 1))
        {
            throw new InvalidDataException("A FITS TFORM field exceeds the table row.");
        }

        var column = count == 1 ? new FitsTileColumn(offset, unit, variable ? form[1] : kind, variable) : default;
        offset += (int)length;
        return column;
    }

    /// <summary>Gets the byte width of a fixed binary-table type.</summary>
    /// <param name="kind">The character that specifies the table element type.</param>
    /// <returns>The storage size.</returns>
    /// <exception cref="InvalidDataException">The binary table type is unknown.</exception>
    internal static int UnitBytes(byte kind) => kind switch
    {
        (byte)'A' or (byte)'B' or (byte)'L' or (byte)'X' => 1,
        (byte)'I' => sizeof(short),
        (byte)'J' or (byte)'E' => sizeof(int),
        (byte)'K' or (byte)'D' or (byte)'C' or (byte)'P' => ShortWidth,
        (byte)'M' or (byte)'Q' => LongWidth,
        _ => throw new InvalidDataException("Unknown FITS binary table column type."),
    };

    /// <summary>Consumes the optional leading repeat count from TFORM.</summary>
    /// <param name="form">The TFORM value to advance.</param>
    /// <returns>The decimal repeat count, defaulting to one.</returns>
    /// <exception cref="InvalidDataException">The repeat count exceeds the supported size.</exception>
    internal static int ReadRepeat(scoped ref ReadOnlySpan<byte> form)
    {
        if (form.IsEmpty || !char.IsAsciiDigit((char)form[0]))
        {
            return 1;
        }

        if (!Utf8Parser.TryParse(form, out int count, out var consumed))
        {
            throw new InvalidDataException("Invalid FITS TFORM repeat count.");
        }

        form = form[consumed..];
        return count;
    }

    /// <summary>Reads a P or Q descriptor using FITS standard section 7.3.5.</summary>
    /// <param name="row">The fixed-size table row.</param>
    /// <param name="heap">The heap, excluding any THEAP gap.</param>
    /// <param name="elementWidth">The byte width of one value of the descriptor's element type.</param>
    /// <returns>The checked heap range, or an empty span for a null descriptor.</returns>
    /// <exception cref="InvalidDataException">The referenced data falls outside the heap.</exception>
    internal ReadOnlySpan<byte> Read(ReadOnlySpan<byte> row, ReadOnlySpan<byte> heap, int elementWidth)
    {
        if (Width == 0)
        {
            return [];
        }

        var descriptor = row[Offset..];
        var count = Width == ShortWidth ? BinaryPrimitives.ReadInt32BigEndian(descriptor) : BinaryPrimitives.ReadInt64BigEndian(descriptor);
        if (count == 0)
        {
            return [];
        }

        var offset = Width == ShortWidth
            ? BinaryPrimitives.ReadInt32BigEndian(descriptor[sizeof(int)..])
            : BinaryPrimitives.ReadInt64BigEndian(descriptor[sizeof(long)..]);
        if (offset < 0 || offset > heap.Length || count < 0 || count > (heap.Length - offset) / elementWidth)
        {
            throw new InvalidDataException("A FITS tile descriptor refers outside its heap.");
        }

        return heap.Slice((int)offset, (int)count * elementWidth);
    }
}
