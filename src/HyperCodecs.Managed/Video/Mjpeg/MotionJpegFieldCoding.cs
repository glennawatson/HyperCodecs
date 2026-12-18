// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Mjpeg;

/// <summary>Describes the field layout of a QuickTime Motion JPEG sample.</summary>
/// <param name="UsesApplication1">Whether samples carry Motion JPEG A field headers.</param>
/// <param name="IsMarkerless">Whether samples carry Motion JPEG B field headers.</param>
/// <param name="FieldCount">The declared count, or zero when the packet states the count.</param>
/// <param name="BottomFirst">Whether the field holding odd output rows is stored first.</param>
internal readonly record struct MotionJpegFieldCoding(bool UsesApplication1, bool IsMarkerless, int FieldCount, bool BottomFirst)
{
    /// <summary>The byte count of the optional QuickTime field handling atom.</summary>
    internal const int FieldAtomBytes = 2;

    /// <summary>The maximum fields stored in one Motion JPEG sample.</summary>
    internal const int MaximumFields = 2;

    /// <summary>The configuration length before the optional JPEG tables stream.</summary>
    internal const int FixedBytes = sizeof(uint) + FieldAtomBytes;

    /// <summary>Gets the identifier stored ahead of a QuickTime field descriptor.</summary>
    private static ReadOnlySpan<byte> FormatA => "mjpa"u8;

    /// <summary>Gets the identifier for the markerless QuickTime format.</summary>
    private static ReadOnlySpan<byte> FormatB => "mjpb"u8;

    /// <summary>Builds the decoder configuration including any quantisation and Huffman defaults.</summary>
    /// <param name="fields">The field count and order, or an empty span when absent.</param>
    /// <param name="markerless">Whether the sample entry describes Motion JPEG B.</param>
    /// <param name="quantisation">The payload of the optional default quantisation table atom.</param>
    /// <param name="huffman">The payload of the optional default Huffman table atom.</param>
    /// <returns>The fixed field configuration followed by a JPEG tables stream when supplied.</returns>
    /// <exception cref="InvalidDataException">The field metadata or default table size is invalid.</exception>
    internal static byte[] CreateConfiguration(ReadOnlySpan<byte> fields, bool markerless, ReadOnlySpan<byte> quantisation, ReadOnlySpan<byte> huffman)
    {
        if (!fields.IsEmpty && (fields.Length != FieldAtomBytes || !IsValid(fields[0], fields[1])))
        {
            throw new InvalidDataException("Invalid QuickTime Motion JPEG field metadata.");
        }

        quantisation = TablePayload(quantisation, JpegMarker.DefineQuantisationTable);
        huffman = TablePayload(huffman, JpegMarker.DefineHuffmanTable);
        var tablesLength = TableBytes(quantisation) + TableBytes(huffman);
        var configuration = new byte[FixedBytes + tablesLength + (tablesLength == 0 ? 0 : sizeof(uint))];
        (markerless ? FormatB : FormatA).CopyTo(configuration);
        fields.CopyTo(configuration.AsSpan(sizeof(uint)));
        if (tablesLength != 0)
        {
            var tables = configuration.AsSpan(FixedBytes);
            WriteMarker(tables, JpegMarker.StartOfImage);
            tables = tables[sizeof(ushort)..];
            var written = WriteTable(tables, quantisation, JpegMarker.DefineQuantisationTable);
            written += WriteTable(tables[written..], huffman, JpegMarker.DefineHuffmanTable);
            WriteMarker(tables[written..], JpegMarker.EndOfImage);
        }

        return configuration;
    }

    /// <summary>Reads the codec's optional container-specific field metadata.</summary>
    /// <param name="configuration">The track's decoder configuration.</param>
    /// <param name="coding">The validated field layout.</param>
    /// <returns>Whether this decoder supports the configuration.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> configuration, out MotionJpegFieldCoding coding)
    {
        coding = default;
        if (configuration.IsEmpty)
        {
            return true;
        }

        var isA = configuration.StartsWith(FormatA);
        var isB = configuration.StartsWith(FormatB);
        if (configuration.Length < FixedBytes || (!isA && !isB))
        {
            return false;
        }

        var fields = configuration[sizeof(uint)..];
        if (!IsValid(fields[0], fields[1]))
        {
            return false;
        }

        const int BottomFirstBoth = 6;
        const int BottomStoredFirst = 14;
        coding = new(isA, isB, fields[0], fields[1] is BottomFirstBoth or BottomStoredFirst);
        return true;
    }

    /// <summary>Normalizes a default-table atom to the table's JPEG payload.</summary>
    /// <param name="source">The atom's contents.</param>
    /// <param name="marker">The expected kind of JPEG table.</param>
    /// <returns>The table definitions without JPEG marker or length bytes.</returns>
    /// <exception cref="InvalidDataException">The table is too large or has invalid marker framing.</exception>
    private static ReadOnlySpan<byte> TablePayload(ReadOnlySpan<byte> source, JpegMarker marker)
    {
        if (source.Length >= sizeof(ushort) && source[0] == byte.MaxValue && source[1] == (byte)marker)
        {
            var rest = source[sizeof(ushort)..];
            var payload = JpegHeader.ReadSegment(ref rest);
            if (!rest.IsEmpty)
            {
                throw new InvalidDataException("Extra data follows the default Motion JPEG table.");
            }

            return payload;
        }

        if (source.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(source) == source.Length)
        {
            source = source[sizeof(ushort)..];
        }

        if (source.Length > ushort.MaxValue - sizeof(ushort))
        {
            throw new InvalidDataException("The default Motion JPEG table is too large.");
        }

        return source;
    }

    /// <summary>Gets the size of a table's JPEG segment, including its marker and length word.</summary>
    /// <param name="payload">The table's definitions.</param>
    /// <returns>The number of bytes to reserve, or zero for an absent table.</returns>
    private static int TableBytes(ReadOnlySpan<byte> payload) => payload.IsEmpty ? 0 : sizeof(uint) + payload.Length;

    /// <summary>Writes a table with standard JPEG segment framing.</summary>
    /// <param name="target">The destination for the marker, length and definitions.</param>
    /// <param name="payload">The table definitions.</param>
    /// <param name="marker">The JPEG table marker.</param>
    /// <returns>The number of bytes written.</returns>
    private static int WriteTable(Span<byte> target, ReadOnlySpan<byte> payload, JpegMarker marker)
    {
        if (payload.IsEmpty)
        {
            return 0;
        }

        WriteMarker(target, marker);
        BinaryPrimitives.WriteUInt16BigEndian(target[sizeof(ushort)..], (ushort)(payload.Length + sizeof(ushort)));
        payload.CopyTo(target[sizeof(uint)..]);
        return TableBytes(payload);
    }

    /// <summary>Writes the prefix and code of one JPEG marker.</summary>
    /// <param name="target">The destination for the marker bytes.</param>
    /// <param name="marker">The marker to write.</param>
    private static void WriteMarker(Span<byte> target, JpegMarker marker)
    {
        target[0] = byte.MaxValue;
        target[1] = (byte)marker;
    }

    /// <summary>Checks the QuickTime field handling table's allowed counts and orders.</summary>
    /// <param name="count">The field count, or zero for unreported order.</param>
    /// <param name="order">The field handling detail byte.</param>
    /// <returns>Whether the values describe a supported storage order.</returns>
    private static bool IsValid(byte count, byte order)
    {
        const byte BottomFirst = 6;
        const byte BottomDisplayedFirst = 9;
        const byte BottomStoredFirst = 14;
        return count switch
        {
            0 or 1 => order == 0,
            MaximumFields => order is 0 or 1 or BottomFirst or BottomDisplayedFirst or BottomStoredFirst,
            _ => false,
        };
    }
}
