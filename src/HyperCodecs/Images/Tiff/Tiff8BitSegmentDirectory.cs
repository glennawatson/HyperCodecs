// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;
using static HyperCodecs.Images.Tiff.ClassicTiffFields;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes the classic TIFF directory for grayscale or luma-chroma segments and any shared JPEG tables.</summary>
internal static class Tiff8BitSegmentDirectory
{
    /// <summary>The number of reference black and white values.</summary>
    internal const int ReferenceCount = 6;

    /// <summary>The byte count of one unsigned RATIONAL.</summary>
    private const int RationalBytes = sizeof(ulong);

    /// <summary>The first entry's position after the header and entry count.</summary>
    private const int FirstEntry = TiffDirectoryReader.ClassicHeaderSize + sizeof(ushort);

    /// <summary>The unsigned byte code used to center both chroma components.</summary>
    private const uint NeutralChroma = 128;

    /// <summary>Appends the classic header, single directory and segment tables.</summary>
    /// <param name="layout">Validated segment geometry and compression.</param>
    /// <param name="lengths">Compressed segment lengths, or empty for uncompressed strips.</param>
    /// <param name="jpegSteps">The shared JPEG quantisation steps, or empty for non-JPEG compression.</param>
    /// <param name="destination">The writer at the start of the TIFF.</param>
    /// <param name="cancellationToken">Cancels writing the directory and tables.</param>
    internal static void Write(
        in Tiff8BitSegmentLayout layout,
        ReadOnlySpan<int> lengths,
        ReadOnlySpan<byte> jpegSteps,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fields = DirectoryOffsets.Create(layout);
        WriteMetadata(layout, lengths, destination, fields);
        if (fields.JpegTableBytes != 0)
        {
            JpegEncoderMarkers.WriteSharedTables(jpegSteps, fields.JpegTablePairs, destination);
            if ((fields.JpegTableBytes & 1) != 0)
            {
                destination.GetSpan(1)[0] = 0;
                destination.Advance(1);
            }
        }

        if (fields.TableBytes == 0)
        {
            return;
        }

        WriteTable(layout, lengths, destination, fields.Pixels, true, cancellationToken);
        WriteTable(layout, lengths, destination, fields.Pixels, false, cancellationToken);
    }

    /// <summary>Returns the file size available for segment payloads after fixed and variable metadata.</summary>
    /// <param name="layout">The layout with its component and segment counts.</param>
    /// <returns>The maximum size of the aligned encoded payload.</returns>
    internal static long MaximumPayload(in Tiff8BitSegmentLayout layout) => uint.MaxValue - (long)DirectoryOffsets.Create(layout).Pixels;

    /// <summary>Writes full-range Rec. 601 black and white reference code pairs.</summary>
    /// <param name="output">The out-of-line RATIONAL array.</param>
    internal static void WriteReferenceCodes(Span<byte> output)
    {
        ReadOnlySpan<uint> references = [0, byte.MaxValue, NeutralChroma, byte.MaxValue, NeutralChroma, byte.MaxValue];
        for (var index = 0; index < references.Length; index++)
        {
            WriteResolution(output[(index * RationalBytes)..], references[index]);
        }
    }

    /// <summary>Writes the image directory and its required out-of-line constants.</summary>
    /// <param name="layout">The segment layout.</param>
    /// <param name="lengths">The actual sizes of compressed segments, if any.</param>
    /// <param name="destination">The forward-only output.</param>
    /// <param name="offsets">The segment table and sample positions.</param>
    private static void WriteMetadata(in Tiff8BitSegmentLayout layout, ReadOnlySpan<int> lengths, IBufferWriter<byte> destination, DirectoryOffsets offsets)
    {
        var metadata = destination.GetSpan(offsets.FixedBytes)[..offsets.FixedBytes];
        "II*\0"u8.CopyTo(metadata);
        BinaryPrimitives.WriteUInt32LittleEndian(metadata[sizeof(uint)..], TiffDirectoryReader.ClassicHeaderSize);
        BinaryPrimitives.WriteUInt16LittleEndian(metadata[TiffDirectoryReader.ClassicHeaderSize..], (ushort)offsets.EntryCount);
        WriteEntries(metadata[FirstEntry..], layout, lengths, offsets);
        for (var offset = offsets.Bits; offset < offsets.XResolution; offset += sizeof(ushort))
        {
            BinaryPrimitives.WriteUInt16LittleEndian(metadata[offset..], TiffSampleLayout.ByteBits);
        }

        WriteResolution(metadata[offsets.XResolution..], 1);
        WriteResolution(metadata[offsets.YResolution..], 1);
        if (layout.Photometric == TiffPhotometric.LumaChroma)
        {
            WriteReferenceCodes(metadata[offsets.References..]);
        }

        destination.Advance(offsets.FixedBytes);
    }

    /// <summary>Writes sorted image file directory entries and the terminal directory pointer.</summary>
    /// <param name="entry">The output starting at the first field.</param>
    /// <param name="layout">The dimensions and compression.</param>
    /// <param name="lengths">The compressed sizes, if applicable.</param>
    /// <param name="offsets">The segment table and sample positions.</param>
    private static void WriteEntries(Span<byte> entry, in Tiff8BitSegmentLayout layout, ReadOnlySpan<int> lengths, DirectoryOffsets offsets)
    {
        var segments = (uint)layout.Count;
        var startOffset = segments == 1 ? offsets.Pixels : offsets.Tables;
        var countOffset = segments == 1 ? (uint)EncodedBytes(layout, lengths, 0) : offsets.Tables + offsets.TableBytes;
        var geometry = layout.Geometry;
        var components = (uint)layout.Components;
        var bits = components == 1 ? TiffSampleLayout.ByteBits : (uint)offsets.Bits;
        entry = WriteEntry(entry, TiffTag.Width, TiffFieldType.Long, 1, (uint)layout.Size.Width);
        entry = WriteEntry(entry, TiffTag.Height, TiffFieldType.Long, 1, (uint)layout.Size.Height);
        entry = WriteEntry(entry, TiffTag.BitsPerSample, TiffFieldType.Short, components, bits);
        entry = WriteEntry(entry, TiffTag.Compression, TiffFieldType.Short, 1, layout.Compression);
        entry = WriteEntry(entry, TiffTag.Photometric, TiffFieldType.Short, 1, (uint)layout.Photometric);
        if (!geometry.Tiled)
        {
            entry = WriteEntry(entry, TiffTag.StripOffsets, TiffFieldType.Long, segments, startOffset);
        }

        entry = WriteEntry(entry, TiffTag.SamplesPerPixel, TiffFieldType.Short, 1, components);
        if (!geometry.Tiled)
        {
            entry = WriteEntry(entry, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)geometry.Height);
            entry = WriteEntry(entry, TiffTag.StripByteCounts, TiffFieldType.Long, segments, countOffset);
        }

        entry = WriteEntry(entry, TiffTag.XResolution, TiffFieldType.Rational, 1, (uint)offsets.XResolution);
        entry = WriteEntry(entry, TiffTag.YResolution, TiffFieldType.Rational, 1, (uint)offsets.YResolution);
        entry = WriteEntry(entry, TiffTag.PlanarConfiguration, TiffFieldType.Short, 1, 1);
        entry = WriteEntry(entry, TiffTag.ResolutionUnit, TiffFieldType.Short, 1, 1);
        if (geometry.Tiled)
        {
            entry = WriteEntry(entry, TiffTag.TileWidth, TiffFieldType.Long, 1, (uint)geometry.Width);
            entry = WriteEntry(entry, TiffTag.TileHeight, TiffFieldType.Long, 1, (uint)geometry.Height);
            entry = WriteEntry(entry, TiffTag.TileOffsets, TiffFieldType.Long, segments, startOffset);
            entry = WriteEntry(entry, TiffTag.TileByteCounts, TiffFieldType.Long, segments, countOffset);
        }

        if (offsets.JpegTableBytes != 0)
        {
            entry = WriteEntry(entry, TiffTag.JpegTables, TiffFieldType.Undefined, (uint)offsets.JpegTableBytes, (uint)offsets.FixedBytes);
        }

        if (layout.Photometric == TiffPhotometric.LumaChroma)
        {
            entry = WriteChromaEntries(entry, layout.Sampling, (uint)offsets.References);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(entry, 0);
    }

    /// <summary>Writes the Section 21 luma-chroma directory fields.</summary>
    /// <param name="entries">The destination at the first chroma field.</param>
    /// <param name="sampling">The horizontal and vertical spacing.</param>
    /// <param name="referenceOffset">The file offset of the reference code pairs.</param>
    /// <returns>The output starting at the next field slot.</returns>
    private static Span<byte> WriteChromaEntries(Span<byte> entries, ImageSize sampling, uint referenceOffset)
    {
        const int Factors = 2;
        var packed = (uint)sampling.Width | ((uint)sampling.Height << TiffSampleLayout.ShortBits);
        entries = WriteEntry(entries, TiffTag.LumaChromaSubsampling, TiffFieldType.Short, Factors, packed);
        entries = WriteEntry(entries, TiffTag.LumaChromaPositioning, TiffFieldType.Short, 1, 1);
        return WriteEntry(entries, TiffTag.ReferenceBlackWhite, TiffFieldType.Rational, ReferenceCount, referenceOffset);
    }

    /// <summary>Appends the segment offsets or lengths in bounded chunks.</summary>
    /// <param name="layout">The segment geometry.</param>
    /// <param name="lengths">The compressed sizes, if present.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="pixelOffset">The position of the first segment in the file.</param>
    /// <param name="writeOffsets">Whether this table records offsets rather than lengths.</param>
    /// <param name="cancellationToken">Cancels between chunks.</param>
    private static void WriteTable(
        in Tiff8BitSegmentLayout layout,
        ReadOnlySpan<int> lengths,
        IBufferWriter<byte> destination,
        uint pixelOffset,
        bool writeOffsets,
        CancellationToken cancellationToken)
    {
        const int TableBatch = 2_048;
        var segments = layout.Count;
        var first = 0;
        while (first < segments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(segments - first, TableBatch);
            var table = destination.GetSpan(count * sizeof(uint));
            for (var index = 0; index < count; index++)
            {
                var bytes = (uint)EncodedBytes(layout, lengths, first + index);
                BinaryPrimitives.WriteUInt32LittleEndian(table[(index * sizeof(uint))..], writeOffsets ? pixelOffset : bytes);
                pixelOffset += bytes + (bytes & 1);
            }

            destination.Advance(count * sizeof(uint));
            first += count;
        }
    }

    /// <summary>Returns the stored byte count excluding word alignment before the next segment.</summary>
    /// <param name="layout">The segment geometry.</param>
    /// <param name="lengths">The measured compressed lengths.</param>
    /// <param name="index">The segment index.</param>
    /// <returns>The value stored in the byte-count field.</returns>
    private static int EncodedBytes(in Tiff8BitSegmentLayout layout, ReadOnlySpan<int> lengths, int index) =>
        lengths.IsEmpty ? layout.StripBytes(index) : lengths[index];

    /// <summary>The positions of the variable-size metadata before the first strip.</summary>
    /// <param name="EntryCount">The number of declared tags.</param>
    /// <param name="Bits">The position after the directory and its next-page offset.</param>
    /// <param name="DepthBytes">The width of an out-of-line BitsPerSample array, or zero for grayscale.</param>
    /// <param name="FixedBytes">The size of the directory and constant value arrays, before JPEG tables.</param>
    /// <param name="JpegTablePairs">The number of shared JPEG table pairs, or zero for non-JPEG strips.</param>
    /// <param name="JpegTableBytes">The size of the unpadded tables-only datastream.</param>
    /// <param name="TableBytes">The size of each non-inline strip offset or count array.</param>
    private readonly record struct DirectoryOffsets(
        int EntryCount,
        int Bits,
        int DepthBytes,
        int FixedBytes,
        int JpegTablePairs,
        int JpegTableBytes,
        uint TableBytes)
    {
        /// <summary>The entries common to grayscale and luma-chroma.</summary>
        private const int BaseEntryCount = 13;

        /// <summary>Subsampling, positioning and reference values required for luma-chroma.</summary>
        private const int ChromaEntryCount = 3;

        /// <summary>Gets the position of the horizontal image resolution.</summary>
        internal int XResolution => Bits + DepthBytes;

        /// <summary>Gets the position of the vertical image resolution.</summary>
        internal int YResolution => XResolution + RationalBytes;

        /// <summary>Gets the position of the reference value array for luma-chroma.</summary>
        internal int References => YResolution + RationalBytes;

        /// <summary>Gets the position of the non-inline strip offset array.</summary>
        internal uint Tables => (uint)(FixedBytes + JpegTableBytes + (JpegTableBytes & 1));

        /// <summary>Gets the position of the first compressed or stored strip.</summary>
        internal uint Pixels => Tables + TableBytes + TableBytes;

        /// <summary>Calculates all storage positions from the selected color and compression.</summary>
        /// <param name="layout">The image and strip declarations.</param>
        /// <returns>The bounded classic TIFF metadata offsets.</returns>
        internal static DirectoryOffsets Create(in Tiff8BitSegmentLayout layout)
        {
            var lumaOnly = layout.Photometric != TiffPhotometric.LumaChroma;
            var jpeg = layout.Compression == TiffCompression.Jpeg;
            var componentPairs = lumaOnly ? 1 : JpegEncoderTables.TablePairs;
            var pairs = jpeg ? componentPairs : 0;
            var count = BaseEntryCount + (lumaOnly ? 0 : ChromaEntryCount) + (jpeg ? 1 : 0) + (layout.Geometry.Tiled ? 1 : 0);
            var bits = FirstEntry + (count * EntryBytes) + sizeof(uint);
            var depthBytes = lumaOnly ? 0 : TiffRedGreenBlue8.Components * sizeof(ushort);
            const int Resolutions = 2;
            var fixedBytes = bits + depthBytes + (RationalBytes * Resolutions) + (lumaOnly ? 0 : ReferenceCount * RationalBytes);
            var jpegBytes = jpeg ? JpegEncoderMarkers.SharedTablesLength(pairs) : 0;
            var tableBytes = layout.Count == 1 ? 0U : (uint)layout.Count * sizeof(uint);
            return new(count, bits, depthBytes, fixedBytes, pairs, jpegBytes, tableBytes);
        }
    }
}
