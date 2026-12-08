// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Reads the quantisation tables defined by T.81 B.2.4.1.</summary>
internal static class JpegQuantisation
{
    /// <summary>The number of tables addressable by a component selector.</summary>
    internal const int TableCount = 4;

    /// <summary>The sample precision requiring eight-bit table entries.</summary>
    private const int BytePrecision = 8;

    /// <summary>Reads table definitions into row-major coefficient order.</summary>
    /// <param name="segment">The DQT marker payload.</param>
    /// <param name="tables">The destination tables indexed by table selector.</param>
    /// <param name="samplePrecision">The sample precision of the frame.</param>
    /// <param name="protectedTables">The mask of container-level tables that the frame cannot redefine.</param>
    /// <exception cref="InvalidDataException">A table is truncated, invalid, or redefines a container table.</exception>
    internal static void Define(ReadOnlySpan<byte> segment, Span<ushort> tables, int samplePrecision, int protectedTables)
    {
        while (!segment.IsEmpty)
        {
            var length = DefinitionBytes(segment[0], out var table);
            if (length == 0 || (samplePrecision == BytePrecision && length != JpegDiscreteCosineTransformOrder.Coefficients))
            {
                throw new InvalidDataException("Invalid JPEG quantisation table selector or precision.");
            }

            if ((protectedTables & (1 << table)) != 0)
            {
                throw new InvalidDataException("JPEG frame redefines a container quantisation table.");
            }

            if (segment.Length <= length)
            {
                throw new InvalidDataException("Truncated JPEG quantisation table.");
            }

            ReadTable(
                segment.Slice(1, length),
                tables.Slice(table * JpegDiscreteCosineTransformOrder.Coefficients, JpegDiscreteCosineTransformOrder.Coefficients),
                length == JpegDiscreteCosineTransformOrder.Coefficients);
            segment = segment[(length + 1)..];
        }
    }

    /// <summary>Reads the table number and entry width from a DQT selector (T.81 B.2.4.1).</summary>
    /// <param name="selector">The combined precision and destination byte.</param>
    /// <param name="table">The table identifier.</param>
    /// <returns>The entry bytes excluding the selector, or zero for an invalid selector.</returns>
    internal static int DefinitionBytes(byte selector, out int table)
    {
        table = selector & JpegHeader.NibbleMask;
        var precision = selector >> JpegHeader.NibbleBits;
        return table < TableCount && precision <= 1 ? JpegDiscreteCosineTransformOrder.Coefficients * (precision + 1) : 0;
    }

    /// <summary>Finds defined quantisation tables using their required nonzero entries.</summary>
    /// <param name="tables">The quantisation storage, initially zeroed by the caller.</param>
    /// <returns>A bit mask of active table selectors.</returns>
    internal static int Defined(ReadOnlySpan<ushort> tables)
    {
        var mask = 0;
        for (var identifier = 0; identifier < TableCount; identifier++)
        {
            if (tables[identifier * JpegDiscreteCosineTransformOrder.Coefficients] != 0)
            {
                mask |= 1 << identifier;
            }
        }

        return mask;
    }

    /// <summary>Reorders one table's positive quantisation values to row-major order.</summary>
    /// <param name="source">The entries in zigzag order.</param>
    /// <param name="table">The table in coefficient order.</param>
    /// <param name="narrow">Whether entries are eight bits rather than sixteen.</param>
    /// <exception cref="InvalidDataException">The table contains a zero quantisation factor.</exception>
    private static void ReadTable(ReadOnlySpan<byte> source, Span<ushort> table, bool narrow)
    {
        var zigzag = JpegDiscreteCosineTransformOrder.Zigzag;
        for (var index = 0; index < zigzag.Length; index++)
        {
            var entry = narrow ? source[index] : BinaryPrimitives.ReadUInt16BigEndian(source[(index * sizeof(ushort))..]);
            if (entry == 0)
            {
                throw new InvalidDataException("Zero JPEG quantisation value.");
            }

            table[zigzag[index]] = entry;
        }
    }
}
