// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Describes an in-memory Section 21 test page.</summary>
/// <param name="Size">The visible dimensions.</param>
/// <param name="Sampling">The chroma sampling factors.</param>
/// <param name="Side">The tile edge or rows per strip.</param>
/// <param name="Tiled">Whether to write tiles.</param>
/// <param name="Planar">Whether the components are separate planes.</param>
/// <param name="Positioning">The chroma positioning tag.</param>
/// <param name="Deflate">Whether the stored segments use zlib compression.</param>
internal sealed record TiffLumaChromaFixture(ImageSize Size, ImageSize Sampling, int Side, bool Tiled, bool Planar, uint Positioning, bool Deflate)
{
    /// <summary>The size of the classic TIFF signature and directory pointer.</summary>
    private const int HeaderBytes = sizeof(ulong);

    /// <summary>The number of components in this fixture.</summary>
    private const uint Components = 3;

    /// <summary>The number of reference black and white codes.</summary>
    private const int References = 6;

    /// <summary>The sample width in the bits-per-sample table.</summary>
    private const ushort Bits = 8;

    /// <summary>The upper SHORT shift in the inline subsampling field.</summary>
    private const int ShortShift = 16;

    /// <summary>Gets whether the supplied bytes use least-significant-bit first order.</summary>
    internal bool Reversed { get; init; }

    /// <summary>Gets whether the supplied samples use horizontal differencing.</summary>
    internal bool Predictor { get; init; }

    /// <summary>Wraps supplied raw sample segments with a sorted classic TIFF directory.</summary>
    /// <param name="page">The geometry and coding.</param>
    /// <param name="segments">The unpacked sample segments in file order.</param>
    /// <param name="limited">Whether to declare studio-range sample values.</param>
    /// <returns>A complete little-endian TIFF file.</returns>
    internal static byte[] Create(TiffLumaChromaFixture page, byte[][] segments, bool limited)
    {
        const int StripEntries = 13;
        var entries = StripEntries + (page.Tiled ? 1 : 0) + (page.Reversed ? 1 : 0) + (page.Predictor ? 1 : 0);
        var bits = HeaderBytes + sizeof(ushort) + (entries * ClassicTiffFields.EntryBytes) + sizeof(uint);
        var reference = bits + ((int)Components * sizeof(ushort));
        var offsets = reference + (References * sizeof(ulong));
        var counts = offsets + (segments.Length * sizeof(uint));
        var pixels = counts + (segments.Length * sizeof(uint));
        var file = new byte[pixels + PackSegments(page, segments)];
        WriteHeader(file, entries, bits, reference, limited);
        WriteEntries(file.AsSpan(HeaderBytes + sizeof(ushort)), page, new((uint)bits, (uint)reference, (uint)offsets, (uint)counts), segments);
        WriteSegments(file, offsets, counts, pixels, segments);
        return file;
    }

    /// <summary>Writes the classic TIFF header, bit depths and coding ranges.</summary>
    /// <param name="file">The output file.</param>
    /// <param name="entries">The directory length.</param>
    /// <param name="bits">The bits-per-sample table offset.</param>
    /// <param name="reference">The reference code table offset.</param>
    /// <param name="limited">Whether to write studio-range reference codes.</param>
    private static void WriteHeader(Span<byte> file, int entries, int bits, int reference, bool limited)
    {
        "II*\0"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file[sizeof(uint)..], HeaderBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(file[HeaderBytes..], (ushort)entries);
        for (var component = 0; component < Components; component++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(file[bits..], Bits);
            bits += sizeof(ushort);
        }

        ReadOnlySpan<uint> full = [0, byte.MaxValue, 128, byte.MaxValue, 128, byte.MaxValue];
        ReadOnlySpan<uint> studio = [16, 235, 128, 240, 128, 240];
        foreach (var code in limited ? studio : full)
        {
            ClassicTiffFields.WriteResolution(file[reference..], code);
            reference += sizeof(ulong);
        }
    }

    /// <summary>Writes the mandatory entries followed by the color metadata.</summary>
    /// <param name="entry">The directory starting at its first entry.</param>
    /// <param name="page">The geometry and coding.</param>
    /// <param name="fields">The locations of external values.</param>
    /// <param name="segments">The stored segments in file order.</param>
    private static void WriteEntries(Span<byte> entry, TiffLumaChromaFixture page, FieldOffsets fields, byte[][] segments)
    {
        const uint Separate = 2;
        const uint DeflateTag = 8;
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Width, TiffFieldType.Long, 1, (uint)page.Size.Width);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Height, TiffFieldType.Long, 1, (uint)page.Size.Height);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.BitsPerSample, TiffFieldType.Short, Components, fields.Bits);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Compression, TiffFieldType.Short, 1, page.Deflate ? DeflateTag : TiffCompression.Uncompressed);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Photometric, TiffFieldType.Short, 1, (uint)TiffPhotometric.LumaChroma);
        if (page.Reversed)
        {
            entry = ClassicTiffFields.WriteEntry(entry, TiffTag.FillOrder, TiffFieldType.Short, 1, Separate);
        }

        entry = WriteGeometry(entry, page, fields, segments, true);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.PlanarConfiguration, TiffFieldType.Short, 1, page.Planar ? Separate : 1);
        if (page.Predictor)
        {
            entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Predictor, TiffFieldType.Short, 1, Separate);
        }

        entry = WriteGeometry(entry, page, fields, segments, false);
        const uint Factors = 2;
        var factors = (uint)page.Sampling.Width | ((uint)page.Sampling.Height << ShortShift);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.LumaChromaSubsampling, TiffFieldType.Short, Factors, factors);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.LumaChromaPositioning, TiffFieldType.Short, 1, page.Positioning);
        _ = ClassicTiffFields.WriteEntry(entry, TiffTag.ReferenceBlackWhite, TiffFieldType.Rational, References, fields.Reference);
    }

    /// <summary>Writes the strip or tile geometry in its directory position.</summary>
    /// <param name="entry">The remaining directory.</param>
    /// <param name="page">The fixture layout.</param>
    /// <param name="fields">The locations of external values.</param>
    /// <param name="segments">The encoded segments.</param>
    /// <param name="beforePlanar">Whether this is the portion before the planar tag.</param>
    /// <returns>The next free field slot.</returns>
    private static Span<byte> WriteGeometry(Span<byte> entry, TiffLumaChromaFixture page, FieldOffsets fields, byte[][] segments, bool beforePlanar)
    {
        var count = (uint)segments.Length;
        var offset = count == 1 ? fields.Counts + sizeof(uint) : fields.Offsets;
        var length = count == 1 ? (uint)segments[0].Length : fields.Counts;
        if (beforePlanar)
        {
            if (!page.Tiled)
            {
                entry = ClassicTiffFields.WriteEntry(entry, TiffTag.StripOffsets, TiffFieldType.Long, count, offset);
            }

            entry = ClassicTiffFields.WriteEntry(entry, TiffTag.SamplesPerPixel, TiffFieldType.Short, 1, Components);
            if (page.Tiled)
            {
                return entry;
            }

            entry = ClassicTiffFields.WriteEntry(entry, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)page.Side);
            return ClassicTiffFields.WriteEntry(entry, TiffTag.StripByteCounts, TiffFieldType.Long, count, length);
        }

        if (!page.Tiled)
        {
            return entry;
        }

        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.TileWidth, TiffFieldType.Long, 1, (uint)page.Side);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.TileHeight, TiffFieldType.Long, 1, (uint)page.Side);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.TileOffsets, TiffFieldType.Long, count, offset);
        return ClassicTiffFields.WriteEntry(entry, TiffTag.TileByteCounts, TiffFieldType.Long, count, length);
    }

    /// <summary>Encodes and measures independently compressed segments.</summary>
    /// <param name="page">The requested compression.</param>
    /// <param name="segments">The segments replaced by their encoded bytes.</param>
    /// <returns>The total stored length including word padding.</returns>
    private static int PackSegments(TiffLumaChromaFixture page, byte[][] segments)
    {
        var bytes = 0;
        for (var index = 0; index < segments.Length; index++)
        {
            if (page.Deflate)
            {
                using var stream = new MemoryStream();
                using (var zlib = new ZLibStream(stream, CompressionLevel.Fastest, leaveOpen: true))
                {
                    zlib.Write(segments[index]);
                }

                segments[index] = stream.ToArray();
            }

            bytes += (segments[index].Length + 1) & -sizeof(ushort);
        }

        return bytes;
    }

    /// <summary>Writes the offset and byte counts and copies each stored segment.</summary>
    /// <param name="file">The output file.</param>
    /// <param name="offsets">The offset table.</param>
    /// <param name="counts">The count table.</param>
    /// <param name="pixels">The first segment's location.</param>
    /// <param name="segments">The independently encoded segments.</param>
    private static void WriteSegments(Span<byte> file, int offsets, int counts, int pixels, byte[][] segments)
    {
        foreach (var segment in segments)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file[offsets..], (uint)pixels);
            BinaryPrimitives.WriteUInt32LittleEndian(file[counts..], (uint)segment.Length);
            segment.CopyTo(file[pixels..]);
            offsets += sizeof(uint);
            counts += sizeof(uint);
            pixels += (segment.Length + 1) & -sizeof(ushort);
        }
    }

    /// <summary>The locations of the non-inline fields.</summary>
    /// <param name="Bits">The sample widths.</param>
    /// <param name="Reference">The reference black and white codes.</param>
    /// <param name="Offsets">The segment offsets.</param>
    /// <param name="Counts">The segment byte counts.</param>
    private readonly record struct FieldOffsets(uint Bits, uint Reference, uint Offsets, uint Counts);
}
