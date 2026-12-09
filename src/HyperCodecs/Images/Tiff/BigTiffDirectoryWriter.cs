// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Tiff;

/// <summary>Serializes the BigTIFF header and the directory for one stripped RGBA8 image.</summary>
internal static class BigTiffDirectoryWriter
{
    /// <summary>Gets the header and directory size, including the terminal next-image file directory offset.</summary>
    internal const int MetadataBytes = FirstEntry + (EntryCount * EntrySize) + sizeof(ulong);

    /// <summary>The Deflate metadata, including Predictor and trailing alignment.</summary>
    internal const int DeflateMetadataBytes = (MetadataBytes + EntrySize + AlignmentMask) & ~AlignmentMask;

    /// <summary>The width of a BigTIFF directory entry.</summary>
    internal const int EntrySize = FieldValueOffset + sizeof(ulong);

    /// <summary>The first entry after the eight-byte directory entry count.</summary>
    internal const int FirstEntry = TiffDirectoryReader.BigHeaderSize + sizeof(ulong);

    /// <summary>The inline unitless RATIONAL value, one over one.</summary>
    internal const ulong UnitResolution = 0x0000_0001_0000_0001;

    /// <summary>The low bits of a BigTIFF-aligned offset.</summary>
    private const int AlignmentMask = sizeof(ulong) - 1;

    /// <summary>The total number of sorted entries in the image directory.</summary>
    private const int EntryCount = 14;

    /// <summary>The field count offset after the two SHORT fields.</summary>
    private const int FieldCountOffset = sizeof(uint);

    /// <summary>The inline value or offset slot after the LONG8 field count.</summary>
    private const int FieldValueOffset = FieldCountOffset + sizeof(ulong);

    /// <summary>The four inline SHORT values for eight bits per channel.</summary>
    private const ulong BitsPerSample = 0x0008_0008_0008_0008;

    /// <summary>Writes the header and sorted directory into a buffer of at least <see cref="MetadataBytes"/>.</summary>
    /// <param name="destination">The bytes starting at the image's header.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="layout">The strip layout.</param>
    internal static void Write(Span<byte> destination, ImageSize size, BigTiffStripLayout layout)
    {
        var offsetSlot = layout.Count == 1 ? layout.FirstOffset : MetadataBytes;
        var lengthSlot = layout.Count == 1 ? layout.FullBytes : MetadataBytes + layout.TableBytes;
        WriteHeader(destination, EntryCount);
        WriteEntries(destination[FirstEntry..], size, layout, new(offsetSlot, lengthSlot, TiffEncodingCompression.Uncompressed));
    }

    /// <summary>Gets the header and directory size for compressed strips.</summary>
    /// <param name="compression">The compression used for the strips.</param>
    /// <returns>The aligned metadata length in bytes.</returns>
    internal static int CompressedMetadataBytes(TiffEncodingCompression compression) =>
        compression == TiffEncodingCompression.Deflate ? DeflateMetadataBytes : MetadataBytes;

    /// <summary>Writes a compressed strip directory with inline values or file-relative table locations.</summary>
    /// <param name="destination">The bytes starting at the file header.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="layout">The strip geometry.</param>
    /// <param name="offsetSlot">The first strip offset or the offset of the strip-offset table.</param>
    /// <param name="lengthSlot">The first strip length or the offset of the strip-length table.</param>
    /// <param name="compression">The compression used for the strips.</param>
    internal static void WriteCompressed(Span<byte> destination, ImageSize size, BigTiffStripLayout layout, ulong offsetSlot, ulong lengthSlot, TiffEncodingCompression compression)
    {
        var count = EntryCount;
        if (compression == TiffEncodingCompression.Deflate)
        {
            destination[(MetadataBytes + EntrySize)..DeflateMetadataBytes].Clear();
            count++;
        }

        WriteHeader(destination, (ulong)count);
        WriteEntries(destination[FirstEntry..], size, layout, new(offsetSlot, lengthSlot, compression));
    }

    /// <summary>Writes consecutive 64-bit strip offsets or byte counts.</summary>
    /// <param name="destination">The bytes to fill, sized to a whole number of LONG8 values.</param>
    /// <param name="layout">The strip layout.</param>
    /// <param name="first">The index of the first strip to describe.</param>
    /// <param name="offsets">Whether to write offsets instead of byte counts.</param>
    internal static void WriteStripValues(Span<byte> destination, BigTiffStripLayout layout, int first, bool offsets)
    {
        if (offsets)
        {
            var start = layout.Offset(first);
            var stride = layout.Stride;
            for (var position = 0; position < destination.Length; position += sizeof(ulong))
            {
                BinaryPrimitives.WriteUInt64LittleEndian(destination[position..], start + ((ulong)(position / sizeof(ulong)) * stride));
            }

            return;
        }

        for (var position = 0; position < destination.Length; position += sizeof(ulong))
        {
            BinaryPrimitives.WriteUInt64LittleEndian(destination[position..], layout.ByteCount(first));
            first++;
        }
    }

    /// <summary>Writes the BigTIFF header and directory entry count.</summary>
    /// <param name="destination">The bytes starting at the file header.</param>
    /// <param name="count">The number of sorted entries.</param>
    internal static void WriteHeader(Span<byte> destination, ulong count)
    {
        // Version 43, eight-byte offsets, then two reserved zero bytes.
        "II+\0\b\0\0\0"u8.CopyTo(destination);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[sizeof(ulong)..], TiffDirectoryReader.BigHeaderSize);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[TiffDirectoryReader.BigHeaderSize..], count);
    }

    /// <summary>Writes a complete twenty-byte entry in file order.</summary>
    /// <param name="entry">The destination entry.</param>
    /// <param name="tag">The TIFF field identifier.</param>
    /// <param name="type">The type of each field element.</param>
    /// <param name="count">The unsigned 64-bit number of elements.</param>
    /// <param name="value">Inline bytes or a file-relative offset.</param>
    /// <returns>The destination starting at the next entry.</returns>
    internal static Span<byte> WriteEntry(Span<byte> entry, TiffTag tag, TiffFieldType type, ulong count, ulong value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(entry, (ushort)tag);
        BinaryPrimitives.WriteUInt16LittleEndian(entry[sizeof(ushort)..], (ushort)type);
        BinaryPrimitives.WriteUInt64LittleEndian(entry[FieldCountOffset..], count);
        BinaryPrimitives.WriteUInt64LittleEndian(entry[FieldValueOffset..], value);
        return entry[EntrySize..];
    }

    /// <summary>Writes the sorted directory entries and a zero next-image file directory offset.</summary>
    /// <param name="entries">The start of the first entry.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="layout">The strip layout.</param>
    /// <param name="slots">The strip fields in the directory.</param>
    private static void WriteEntries(Span<byte> entries, ImageSize size, BigTiffStripLayout layout, StripSlots slots)
    {
        const ulong UnassociatedAlpha = 2;
        var stripCount = (ulong)layout.Count;
        entries = WriteEntry(entries, TiffTag.Width, TiffFieldType.Long, 1, (uint)size.Width);
        entries = WriteEntry(entries, TiffTag.Height, TiffFieldType.Long, 1, (uint)size.Height);
        entries = WriteEntry(entries, TiffTag.BitsPerSample, TiffFieldType.Short, ImageSize.PixelBytes, BitsPerSample);
        entries = WriteEntry(entries, TiffTag.Compression, TiffFieldType.Short, 1, (ushort)slots.Compression);
        entries = WriteEntry(entries, TiffTag.Photometric, TiffFieldType.Short, 1, (uint)TiffPhotometric.RedGreenBlue);
        entries = WriteEntry(entries, TiffTag.StripOffsets, TiffFieldType.Long8, stripCount, slots.Offsets);
        entries = WriteEntry(entries, TiffTag.SamplesPerPixel, TiffFieldType.Short, 1, ImageSize.PixelBytes);
        entries = WriteEntry(entries, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)layout.RowsPerStrip);
        entries = WriteEntry(entries, TiffTag.StripByteCounts, TiffFieldType.Long8, stripCount, slots.Lengths);
        entries = WriteEntry(entries, TiffTag.XResolution, TiffFieldType.Rational, 1, UnitResolution);
        entries = WriteEntry(entries, TiffTag.YResolution, TiffFieldType.Rational, 1, UnitResolution);
        entries = WriteEntry(entries, TiffTag.PlanarConfiguration, TiffFieldType.Short, 1, 1);
        entries = WriteEntry(entries, TiffTag.ResolutionUnit, TiffFieldType.Short, 1, 1);
        if (slots.Compression == TiffEncodingCompression.Deflate)
        {
            const ulong HorizontalDifferencing = 2;
            entries = WriteEntry(entries, TiffTag.Predictor, TiffFieldType.Short, 1, HorizontalDifferencing);
        }

        entries = WriteEntry(entries, TiffTag.ExtraSamples, TiffFieldType.Short, 1, UnassociatedAlpha);
        BinaryPrimitives.WriteUInt64LittleEndian(entries, 0);
    }

    /// <summary>The strip directory fields, stored inline for a single strip.</summary>
    /// <param name="Offsets">The strip offset or the location of the offset table.</param>
    /// <param name="Lengths">The strip byte count or the location of the byte-count table.</param>
    /// <param name="Compression">The compression used for the strip payloads.</param>
    private readonly record struct StripSlots(ulong Offsets, ulong Lengths, TiffEncodingCompression Compression);
}
