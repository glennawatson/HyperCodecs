// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;
using static HyperCodecs.Images.Tiff.BigTiffDirectoryWriter;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes one BigTIFF JPEG directory and locates its aligned auxiliary fields.</summary>
/// <param name="Geometry">The visible page and stored strip or tile dimensions.</param>
/// <param name="Sampling">The JPEG sampling factors.</param>
internal readonly record struct BigTiffJpegDirectory(TiffGeometry Geometry, JpegEncoderSampling Sampling)
{
    /// <summary>The base strip directory entries, including JPEGTables.</summary>
    private const int StripEntries = 14;

    /// <summary>The additional luma-chroma subsampling, positioning and reference entries.</summary>
    private const int ChromaEntries = 3;

    /// <summary>Three inline SHORTs with a sample depth of eight.</summary>
    private const ulong LumaChromaBits = 0x0000_0008_0008_0008;

    /// <summary>Gets the segment count without narrowing it to the managed array range.</summary>
    internal long Count => (long)Geometry.Across * Geometry.Down;

    /// <summary>Gets the aligned shared JPEG table offset following the directory and references.</summary>
    internal int JpegTablesOffset => ReferenceOffset + (Gray ? 0 : Tiff8BitSegmentDirectory.ReferenceCount * sizeof(ulong));

    /// <summary>Gets the size of the abbreviated tables-only JPEG datastream.</summary>
    internal int JpegTablesLength => JpegEncoderMarkers.SharedTablesLength(Sampling.TablePairs);

    /// <summary>Gets the first position available for the segment-offset table.</summary>
    internal long OffsetTable => Align(JpegTablesOffset + JpegTablesLength);

    /// <summary>Gets the first position available for the segment-length table.</summary>
    internal long LengthTable => OffsetTable + IndexBytes;

    /// <summary>Gets the position of the first JPEG segment, after both LONG8 tables.</summary>
    internal long FirstPayload => LengthTable + IndexBytes;

    /// <summary>Gets whether the JPEG frame stores one grayscale channel.</summary>
    private bool Gray => Sampling.Color == JpegColor.Gray;

    /// <summary>Gets the sorted image file directory entry count.</summary>
    private int EntryCount => StripEntries + (Gray ? 0 : ChromaEntries) + (Geometry.Tiled ? 1 : 0);

    /// <summary>Gets the position of the optional six RATIONAL reference values.</summary>
    private int ReferenceOffset => Align(FirstEntry + (EntryCount * EntrySize) + sizeof(ulong));

    /// <summary>Gets the extent of one LONG8 table, or zero when stored inline.</summary>
    private long IndexBytes => Count == 1 ? 0 : Count * sizeof(ulong);

    /// <summary>Writes the metadata preceding the shared JPEG tables.</summary>
    /// <param name="metadata">Writable storage ending at the shared tables offset.</param>
    /// <param name="firstLength">The first segment length, used for an inline array.</param>
    internal void Write(Span<byte> metadata, ulong firstLength)
    {
        metadata.Clear();
        WriteHeader(metadata, (ulong)EntryCount);
        var count = (ulong)Count;
        var offsets = (ulong)(count == 1 ? FirstPayload : OffsetTable);
        var lengths = count == 1 ? firstLength : (ulong)LengthTable;
        var entries = WriteCommonEntries(metadata[FirstEntry..], count, offsets, lengths);
        if (Geometry.Tiled)
        {
            entries = WriteEntry(entries, TiffTag.TileWidth, TiffFieldType.Long, 1, (uint)Geometry.Width);
            entries = WriteEntry(entries, TiffTag.TileHeight, TiffFieldType.Long, 1, (uint)Geometry.Height);
            entries = WriteEntry(entries, TiffTag.TileOffsets, TiffFieldType.Long8, count, offsets);
            entries = WriteEntry(entries, TiffTag.TileByteCounts, TiffFieldType.Long8, count, lengths);
        }

        entries = WriteEntry(entries, TiffTag.JpegTables, TiffFieldType.Undefined, (uint)JpegTablesLength, (uint)JpegTablesOffset);
        if (!Gray)
        {
            WriteChroma(entries, metadata[ReferenceOffset..]);
        }
    }

    /// <summary>Rounds a metadata position up to a BigTIFF value boundary.</summary>
    /// <param name="value">The unaligned nonnegative position.</param>
    /// <returns>The aligned position.</returns>
    private static int Align(int value) => (value + (sizeof(ulong) - 1)) & ~(sizeof(ulong) - 1);

    /// <summary>Writes the early sorted entries and the strip fields when applicable.</summary>
    /// <param name="entries">The first image file directory entry.</param>
    /// <param name="count">The number of segments.</param>
    /// <param name="offsets">The inline offset or the table location.</param>
    /// <param name="lengths">The inline length or the table location.</param>
    /// <returns>The first remaining entry location.</returns>
    private Span<byte> WriteCommonEntries(Span<byte> entries, ulong count, ulong offsets, ulong lengths)
    {
        var channels = (uint)Sampling.Components;
        entries = WriteEntry(entries, TiffTag.Width, TiffFieldType.Long, 1, (uint)Geometry.Size.Width);
        entries = WriteEntry(entries, TiffTag.Height, TiffFieldType.Long, 1, (uint)Geometry.Size.Height);
        entries = WriteEntry(entries, TiffTag.BitsPerSample, TiffFieldType.Short, channels, Gray ? TiffSampleLayout.ByteBits : LumaChromaBits);
        entries = WriteEntry(entries, TiffTag.Compression, TiffFieldType.Short, 1, TiffCompression.Jpeg);
        var color = Gray ? TiffPhotometric.BlackIsZero : TiffPhotometric.LumaChroma;
        entries = WriteEntry(entries, TiffTag.Photometric, TiffFieldType.Short, 1, (uint)color);
        if (!Geometry.Tiled)
        {
            entries = WriteEntry(entries, TiffTag.StripOffsets, TiffFieldType.Long8, count, offsets);
        }

        entries = WriteEntry(entries, TiffTag.SamplesPerPixel, TiffFieldType.Short, 1, channels);
        if (!Geometry.Tiled)
        {
            entries = WriteEntry(entries, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)Geometry.Height);
            entries = WriteEntry(entries, TiffTag.StripByteCounts, TiffFieldType.Long8, count, lengths);
        }

        entries = WriteEntry(entries, TiffTag.XResolution, TiffFieldType.Rational, 1, UnitResolution);
        entries = WriteEntry(entries, TiffTag.YResolution, TiffFieldType.Rational, 1, UnitResolution);
        entries = WriteEntry(entries, TiffTag.PlanarConfiguration, TiffFieldType.Short, 1, 1);
        return WriteEntry(entries, TiffTag.ResolutionUnit, TiffFieldType.Short, 1, 1);
    }

    /// <summary>Writes centered, full-range Rec. 601 color metadata.</summary>
    /// <param name="entries">The remaining image file directory entries.</param>
    /// <param name="references">The out-of-line reference codes.</param>
    private void WriteChroma(Span<byte> entries, Span<byte> references)
    {
        const uint Factors = 2;
        var spacing = (uint)Sampling.Horizontal | ((uint)Sampling.Vertical << TiffSampleLayout.ShortBits);
        entries = WriteEntry(entries, TiffTag.LumaChromaSubsampling, TiffFieldType.Short, Factors, spacing);
        entries = WriteEntry(entries, TiffTag.LumaChromaPositioning, TiffFieldType.Short, 1, 1);
        _ = WriteEntry(entries, TiffTag.ReferenceBlackWhite, TiffFieldType.Rational, Tiff8BitSegmentDirectory.ReferenceCount, (uint)ReferenceOffset);
        Tiff8BitSegmentDirectory.WriteReferenceCodes(references);
    }
}
