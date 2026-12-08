// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Builds small, exact compression-7 images without external fixture files.</summary>
internal static class TiffJpegFixtures
{
    /// <summary>The size of the fixed classic TIFF field entry.</summary>
    private const int EntryBytes = 12;

    /// <summary>The width of the entry's tag and type prefix.</summary>
    private const int FieldPrefix = sizeof(ushort) + sizeof(ushort);

    /// <summary>The position of the first entry, following the signature and count.</summary>
    private const int FirstEntry = sizeof(ulong) + sizeof(ushort);

    /// <summary>The number of baseline entries shared by stripped and tiled cases, counting one size tag.</summary>
    private const int BaseEntries = 9;

    /// <summary>The number of bits in each fixture sample.</summary>
    private const int SampleBits = 8;

    /// <summary>The RGB and YCbCr component count.</summary>
    private const int ColorComponents = 3;

    /// <summary>Gets a JPEG header's fixed precision.</summary>
    private const byte Precision = SampleBits;

    /// <summary>Creates a single MCU-grid JPEG with constant samples of 128 or 64/128/192.</summary>
    /// <param name="size">The JPEG frame dimensions.</param>
    /// <param name="components">The JPEG component count.</param>
    /// <param name="hasTables">Whether to include local table definitions.</param>
    /// <param name="neutral">Whether every component is 128.</param>
    /// <param name="redGreenBlueIdentifiers">Whether to name the components R, G and B rather than 1, 2 and 3.</param>
    /// <returns>A complete or abbreviated JPEG datastream.</returns>
    internal static byte[] Jpeg(ImageSize size, int components, bool hasTables, bool neutral, bool redGreenBlueIdentifiers)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write([byte.MaxValue, (byte)JpegMarker.StartOfImage]);
        if (hasTables)
        {
            WriteTableMarkers(writer);
        }

        WriteHeaders(writer, size, components, redGreenBlueIdentifiers);
        WriteEntropy(writer, size, components, neutral);
        writer.Write([byte.MaxValue, (byte)JpegMarker.EndOfImage]);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Creates global tables, including a DRI that must not affect segment decoding.</summary>
    /// <returns>A tables-only JPEG stream.</returns>
    internal static byte[] SharedTables()
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write([byte.MaxValue, (byte)JpegMarker.StartOfImage]);
        WriteTableMarkers(writer);
        WriteMarker(writer, JpegMarker.DefineRestartInterval, sizeof(ushort));
        writer.Write<byte>([0, 1]);
        writer.Write([byte.MaxValue, (byte)JpegMarker.EndOfImage]);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Places the supplied JPEG segments and optional shared tables into a classic TIFF.</summary>
    /// <param name="size">The visible image dimensions.</param>
    /// <param name="side">The stored tile dimensions or the number of rows per strip.</param>
    /// <param name="photo">The TIFF photometric declaration.</param>
    /// <param name="tiled">Whether to write tiles instead of strips.</param>
    /// <param name="segments">The complete or abbreviated JPEG streams.</param>
    /// <param name="tables">The optional tables-only JPEG stream.</param>
    /// <returns>An in-memory little-endian TIFF file.</returns>
    internal static byte[] Wrap(ImageSize size, int side, TiffPhotometric photo, bool tiled, byte[][] segments, byte[] tables)
    {
        const int LumaChromaEntries = 2;
        const int ReferenceBytes = 48;
        var lumaChroma = photo == TiffPhotometric.LumaChroma;
        var color = photo is TiffPhotometric.RedGreenBlue or TiffPhotometric.LumaChroma;
        var count = BaseEntries + (tiled ? 1 : 0) + (tables.Length == 0 ? 0 : 1) + (lumaChroma ? LumaChromaEntries : 0);
        var bits = FirstEntry + (count * EntryBytes) + sizeof(uint);
        var reference = bits + (color ? ColorComponents * sizeof(ushort) : 0);
        var offsets = reference + (lumaChroma ? ReferenceBytes : 0);
        var tableBytes = segments.Length > 1 ? segments.Length * sizeof(uint) : 0;
        var counts = offsets + tableBytes;
        var jpegTables = counts + tableBytes;
        var pixels = jpegTables + AlignWord(tables.Length);
        var fixture = new byte[pixels + DataLength(segments)];
        "II*\0"u8.CopyTo(fixture);
        BinaryPrimitives.WriteUInt32LittleEndian(fixture.AsSpan(sizeof(uint)), sizeof(ulong));
        BinaryPrimitives.WriteUInt16LittleEndian(fixture.AsSpan(sizeof(ulong)), (ushort)count);
        var tablesSlot = TablesSlot(tables, jpegTables);
        WriteEntries(fixture.AsSpan(FirstEntry), size, side, photo, tiled, new(bits, reference, offsets, counts, tablesSlot, pixels, segments.Length, segments[0].Length, tables.Length));
        WriteOutOfLine(fixture, color, lumaChroma, bits, reference, tables, jpegTables);
        WriteSegments(fixture, offsets, counts, pixels, segments);
        return fixture;
    }

    /// <summary>Writes the TIFF directory in tag order.</summary>
    /// <param name="entry">The destination at the first field.</param>
    /// <param name="size">The visible image dimensions.</param>
    /// <param name="side">The stored tile edge or strip height.</param>
    /// <param name="photo">The declared photometric interpretation.</param>
    /// <param name="tiled">Whether offsets and counts are tile fields.</param>
    /// <param name="storage">The locations of out-of-line values and JPEG segments.</param>
    private static void WriteEntries(Span<byte> entry, ImageSize size, int side, TiffPhotometric photo, bool tiled, in FixtureStorage storage)
    {
        var samples = photo is TiffPhotometric.RedGreenBlue or TiffPhotometric.LumaChroma ? ColorComponents : 1;
        entry = Long(entry, TiffTag.Width, 1, size.Width);
        entry = Long(entry, TiffTag.Height, 1, size.Height);
        entry = Field(entry, TiffTag.BitsPerSample, TiffFieldType.Short, samples, samples == 1 ? SampleBits : storage.Bits);
        entry = Field(entry, TiffTag.Compression, TiffFieldType.Short, 1, (int)TiffCompression.Jpeg);
        entry = Field(entry, TiffTag.Photometric, TiffFieldType.Short, 1, (int)photo);
        entry = tiled ? WriteTileFields(entry, side, samples, storage) : WriteStripFields(entry, side, samples, storage);
        if (storage.TablesLength != 0)
        {
            entry = Field(entry, TiffTag.JpegTables, TiffFieldType.Undefined, storage.TablesLength, storage.Tables);
        }

        if (photo != TiffPhotometric.LumaChroma)
        {
            return;
        }

        const int NoSubsampling = (1 << (sizeof(ushort) * SampleBits)) | 1;
        const int SamplingAxes = 2;
        const int ReferenceValues = 6;
        entry = Field(entry, TiffTag.LumaChromaSubsampling, TiffFieldType.Short, SamplingAxes, NoSubsampling);
        _ = Field(entry, TiffTag.ReferenceBlackWhite, TiffFieldType.Rational, ReferenceValues, storage.Reference);
    }

    /// <summary>Returns the value slot for a tables-only datastream, including short malformed fixtures.</summary>
    /// <param name="tables">The stream bytes.</param>
    /// <param name="offset">The position of an out-of-line stream.</param>
    /// <returns>The inline bytes or the stream offset.</returns>
    private static int TablesSlot(ReadOnlySpan<byte> tables, int offset)
    {
        if (tables.Length > sizeof(uint))
        {
            return offset;
        }

        Span<byte> inline = stackalloc byte[sizeof(uint)];
        inline.Clear();
        tables.CopyTo(inline);
        return BinaryPrimitives.ReadInt32LittleEndian(inline);
    }

    /// <summary>Writes strip field values in sorted order through StripByteCounts.</summary>
    /// <param name="entry">The first unwritten field.</param>
    /// <param name="rows">The number of rows per strip.</param>
    /// <param name="samples">The number of JPEG components.</param>
    /// <param name="storage">The strip offsets and byte counts.</param>
    /// <returns>The cursor after the strip fields.</returns>
    private static Span<byte> WriteStripFields(Span<byte> entry, int rows, int samples, scoped in FixtureStorage storage)
    {
        entry = Long(entry, TiffTag.StripOffsets, storage.Segments, storage.Segments == 1 ? storage.Pixels : storage.Offsets);
        entry = Field(entry, TiffTag.SamplesPerPixel, TiffFieldType.Short, 1, samples);
        entry = Long(entry, TiffTag.RowsPerStrip, 1, rows);
        return Long(entry, TiffTag.StripByteCounts, storage.Segments, storage.Segments == 1 ? storage.FirstLength : storage.Counts);
    }

    /// <summary>Writes tile field values in sorted order through TileByteCounts.</summary>
    /// <param name="entry">The first unwritten field.</param>
    /// <param name="side">The tile width and height.</param>
    /// <param name="samples">The number of JPEG components.</param>
    /// <param name="storage">The tile offsets and byte counts.</param>
    /// <returns>The cursor after the tile fields.</returns>
    private static Span<byte> WriteTileFields(Span<byte> entry, int side, int samples, scoped in FixtureStorage storage)
    {
        entry = Field(entry, TiffTag.SamplesPerPixel, TiffFieldType.Short, 1, samples);
        entry = Long(entry, TiffTag.TileWidth, 1, side);
        entry = Long(entry, TiffTag.TileHeight, 1, side);
        entry = Long(entry, TiffTag.TileOffsets, storage.Segments, storage.Segments == 1 ? storage.Pixels : storage.Offsets);
        return Long(entry, TiffTag.TileByteCounts, storage.Segments, storage.Segments == 1 ? storage.FirstLength : storage.Counts);
    }

    /// <summary>Writes an unsigned LONG directory field.</summary>
    /// <param name="entry">The first unwritten field.</param>
    /// <param name="tag">The TIFF tag.</param>
    /// <param name="count">The element count.</param>
    /// <param name="value">The inline value or the pointer.</param>
    /// <returns>The next directory entry.</returns>
    private static Span<byte> Long(Span<byte> entry, TiffTag tag, int count, int value) => Field(entry, tag, TiffFieldType.Long, count, value);

    /// <summary>Writes one TIFF field to the fixture's little-endian directory.</summary>
    /// <param name="entry">The first unwritten field.</param>
    /// <param name="tag">The TIFF tag.</param>
    /// <param name="type">The TIFF field type.</param>
    /// <param name="count">The field's element count.</param>
    /// <param name="value">The inline value or the pointer.</param>
    /// <returns>The next directory entry.</returns>
    private static Span<byte> Field(Span<byte> entry, TiffTag tag, TiffFieldType type, int count, int value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(entry, (ushort)tag);
        BinaryPrimitives.WriteUInt16LittleEndian(entry[sizeof(ushort)..], (ushort)type);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[FieldPrefix..], (uint)count);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[(FieldPrefix + sizeof(uint))..], (uint)value);
        return entry[EntryBytes..];
    }

    /// <summary>Writes shared JPEG tables and the color fields that do not fit inline.</summary>
    /// <param name="fixture">The complete fixture.</param>
    /// <param name="color">Whether the frame has three components.</param>
    /// <param name="lumaChroma">Whether the page uses full-range Rec. 601 levels.</param>
    /// <param name="bits">The out-of-line BitsPerSample offset.</param>
    /// <param name="reference">The ReferenceBlackWhite offset.</param>
    /// <param name="tables">The default JPEG tables stream.</param>
    /// <param name="jpegTables">The location of the tables stream.</param>
    private static void WriteOutOfLine(byte[] fixture, bool color, bool lumaChroma, int bits, int reference, byte[] tables, int jpegTables)
    {
        if (color)
        {
            for (var index = 0; index < ColorComponents; index++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(fixture.AsSpan(bits + (index * sizeof(ushort))), Precision);
            }
        }

        if (lumaChroma)
        {
            ReadOnlySpan<uint> levels = [0, byte.MaxValue, 128, byte.MaxValue, 128, byte.MaxValue];
            foreach (var level in levels)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(fixture.AsSpan(reference), level);
                BinaryPrimitives.WriteUInt32LittleEndian(fixture.AsSpan(reference + sizeof(uint)), 1);
                reference += sizeof(uint) + sizeof(uint);
            }
        }

        tables.AsSpan().CopyTo(fixture.AsSpan(jpegTables));
    }

    /// <summary>Writes each JPEG stream and the corresponding out-of-line offset and length.</summary>
    /// <param name="fixture">The complete fixture.</param>
    /// <param name="offsets">The strip or tile offset array position.</param>
    /// <param name="counts">The strip or tile length array position.</param>
    /// <param name="pixels">The first encoded segment position.</param>
    /// <param name="segments">The encoded segments.</param>
    private static void WriteSegments(byte[] fixture, int offsets, int counts, int pixels, byte[][] segments)
    {
        foreach (var segment in segments)
        {
            if (segments.Length > 1)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(fixture.AsSpan(offsets), (uint)pixels);
                BinaryPrimitives.WriteUInt32LittleEndian(fixture.AsSpan(counts), (uint)segment.Length);
                offsets += sizeof(uint);
                counts += sizeof(uint);
            }

            segment.AsSpan().CopyTo(fixture.AsSpan(pixels));
            pixels += AlignWord(segment.Length);
        }
    }

    /// <summary>Finds the storage size of all word-aligned segments.</summary>
    /// <param name="segments">The encoded segments.</param>
    /// <returns>The combined size including word padding.</returns>
    private static int DataLength(byte[][] segments)
    {
        var length = 0;
        foreach (var segment in segments)
        {
            length += AlignWord(segment.Length);
        }

        return length;
    }

    /// <summary>Rounds a length up to the next word boundary.</summary>
    /// <param name="length">The unpadded length.</param>
    /// <returns>The length with any required padding.</returns>
    private static int AlignWord(int length) => (length + 1) & -sizeof(ushort);

    /// <summary>Writes the synthetic JPEG's quantisation and canonical Huffman definitions.</summary>
    /// <param name="writer">The destination after SOI.</param>
    private static void WriteTableMarkers(ArrayBufferWriter<byte> writer)
    {
        const byte RemainingCoefficientsTable = 0x10;
        const byte LargeCategory = 10;
        const int Coefficients = 64;
        WriteMarker(writer, JpegMarker.DefineQuantisationTable, 1 + Coefficients);
        writer.Write<byte>([0]);
        writer.GetSpan(Coefficients)[..Coefficients].Fill(1);
        writer.Advance(Coefficients);
        WriteHuffman(writer, 0, sizeof(ushort), [0, LargeCategory]);
        WriteHuffman(writer, RemainingCoefficientsTable, 1, [0]);
    }

    /// <summary>Defines one tiny canonical Huffman table with symbols of a single length.</summary>
    /// <param name="writer">The JPEG destination.</param>
    /// <param name="selector">The table class and identifier.</param>
    /// <param name="length">The canonical code length used by every symbol.</param>
    /// <param name="symbols">The ordered symbols.</param>
    private static void WriteHuffman(ArrayBufferWriter<byte> writer, byte selector, int length, ReadOnlySpan<byte> symbols)
    {
        const int CodeLengths = 16;
        WriteMarker(writer, JpegMarker.DefineHuffmanTable, 1 + CodeLengths + symbols.Length);
        writer.Write([selector]);
        var counts = writer.GetSpan(CodeLengths)[..CodeLengths];
        counts.Clear();
        counts[length - 1] = (byte)symbols.Length;
        writer.Advance(CodeLengths);
        writer.Write(symbols);
    }

    /// <summary>Writes baseline SOF and interleaved SOS markers.</summary>
    /// <param name="writer">The JPEG destination.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="components">The component count.</param>
    /// <param name="redGreenBlueIdentifiers">Whether the component identifiers resemble direct RGB.</param>
    private static void WriteHeaders(ArrayBufferWriter<byte> writer, ImageSize size, int components, bool redGreenBlueIdentifiers)
    {
        const int FrameFields = 6;
        const int ScanFields = 4;
        const int SelectorSize = 2;
        const byte FullSampling = 0x11;
        const byte LastCoefficient = 63;
        var identifiers = redGreenBlueIdentifiers ? "RGB"u8 : "\u0001\u0002\u0003"u8;
        WriteMarker(writer, JpegMarker.StartOfFrame0, FrameFields + (components * JpegHeader.ComponentBytes));
        writer.Write([Precision, (byte)(size.Height >> SampleBits), (byte)size.Height, (byte)(size.Width >> SampleBits), (byte)size.Width, (byte)components]);
        foreach (var identifier in identifiers[..components])
        {
            writer.Write<byte>([identifier, FullSampling, 0]);
        }

        WriteMarker(writer, JpegMarker.StartOfScan, ScanFields + (components * SelectorSize));
        writer.Write([(byte)components]);
        foreach (var identifier in identifiers[..components])
        {
            writer.Write<byte>([identifier, 0]);
        }

        writer.Write<byte>([0, LastCoefficient, 0]);
    }

    /// <summary>Writes only average coefficients, keeping every pixel constant within the frame.</summary>
    /// <param name="writer">The JPEG destination.</param>
    /// <param name="size">The dimensions of the synthetic frame.</param>
    /// <param name="components">The frame component count.</param>
    /// <param name="neutral">Whether every component is 128.</param>
    private static void WriteEntropy(ArrayBufferWriter<byte> writer, ImageSize size, int components, bool neutral)
    {
        const int LargeCategory = 10;
        const uint HalfCategory = 1U << (LargeCategory - 1);
        const uint AverageCodeLength = 2;
        const uint NonzeroAverage = (1U << JpegEncoderTables.LengthBits) | AverageCodeLength;
        const uint EndOfBlock = 1;
        Span<byte> scratch = stackalloc byte[64];
        var entropy = new JpegEntropyWriter<IBufferWriter<byte>>(writer, scratch);
        var blocks = (((size.Width - 1) / SampleBits) + 1) * (((size.Height - 1) / SampleBits) + 1);
        for (var block = 0; block < blocks; block++)
        {
            for (var channel = 0; channel < components; channel++)
            {
                if (neutral || block != 0 || channel == 1)
                {
                    entropy.Write(AverageCodeLength, 0, 0);
                }
                else
                {
                    entropy.Write(NonzeroAverage, channel == 0 ? HalfCategory - 1 : HalfCategory, LargeCategory);
                }

                entropy.Write(EndOfBlock, 0, 0);
            }
        }

        entropy.Finish();
    }

    /// <summary>Writes a JPEG marker and its big-endian payload length.</summary>
    /// <param name="writer">The JPEG destination.</param>
    /// <param name="marker">The marker code.</param>
    /// <param name="payload">The number of following payload bytes.</param>
    private static void WriteMarker(ArrayBufferWriter<byte> writer, JpegMarker marker, int payload)
    {
        var length = payload + sizeof(ushort);
        writer.Write([byte.MaxValue, (byte)marker, (byte)(length >> SampleBits), (byte)length]);
    }

    /// <summary>The file-relative locations of TIFF auxiliary fields and pixels.</summary>
    /// <param name="Bits">The BitsPerSample array offset.</param>
    /// <param name="Reference">The YCbCr reference values offset.</param>
    /// <param name="Offsets">The segment offsets table position.</param>
    /// <param name="Counts">The segment byte counts table position.</param>
    /// <param name="Tables">The shared JPEG tables slot value.</param>
    /// <param name="Pixels">The first JPEG frame position.</param>
    /// <param name="Segments">The number of encoded frames.</param>
    /// <param name="FirstLength">The size of the first encoded frame.</param>
    /// <param name="TablesLength">The byte length of the global tables stream.</param>
    private readonly record struct FixtureStorage(int Bits, int Reference, int Offsets, int Counts, int Tables, int Pixels, int Segments, int FirstLength, int TablesLength);
}
