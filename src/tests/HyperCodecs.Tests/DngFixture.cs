// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Writes specification-derived DNG fixtures independently of the reader.</summary>
internal static class DngFixture
{
    /// <summary>The width of the small raw reference image.</summary>
    internal const int Width = 3;

    /// <summary>The number of raw reference rows.</summary>
    internal const int Height = 2;

    /// <summary>The reference sensor precision.</summary>
    private const int PackedDepth = 12;

    /// <summary>The precision of the SIMD benchmark data.</summary>
    private const int ByteDepth = 8;

    /// <summary>The TIFF unsigned short field code.</summary>
    private const ushort Short = 3;

    /// <summary>The TIFF unsigned long field code.</summary>
    private const ushort Long = 4;

    /// <summary>The TIFF-EP color filter photometric code.</summary>
    private const ushort ColorFilterArray = 32_803;

    /// <summary>The TIFF byte field code.</summary>
    private const ushort Byte = 1;

    /// <summary>The tag that distinguishes a thumbnail from a primary image.</summary>
    private const ushort NewSubfileTypeTag = 254;

    /// <summary>The tag for the stored column count.</summary>
    private const ushort WidthTag = 256;

    /// <summary>The tag for the stored row count.</summary>
    private const ushort HeightTag = 257;

    /// <summary>The tag for the precision of each sample.</summary>
    private const ushort BitsPerSampleTag = 258;

    /// <summary>The tag for the compression code.</summary>
    private const ushort CompressionTag = 259;

    /// <summary>The tag for the TIFF sample color interpretation.</summary>
    private const ushort PhotometricTag = 262;

    /// <summary>The tag for the strip location.</summary>
    private const ushort StripOffsetsTag = 273;

    /// <summary>The tag for the image orientation code.</summary>
    private const ushort OrientationTag = 274;

    /// <summary>The tag for the number of samples per pixel.</summary>
    private const ushort SamplesPerPixelTag = 277;

    /// <summary>The tag for the number of rows in a strip.</summary>
    private const ushort RowsPerStripTag = 278;

    /// <summary>The tag for the length of the encoded strip.</summary>
    private const ushort StripByteCountsTag = 279;

    /// <summary>The tag for the child directory pointer.</summary>
    private const ushort SubImageFileDirectoriesTag = 330;

    /// <summary>The tag for the color filter repeat dimensions.</summary>
    private const ushort ColorFilterArrayRepeatTag = 33_421;

    /// <summary>The tag for the color filter plane indices.</summary>
    private const ushort ColorFilterArrayPatternTag = 33_422;

    /// <summary>The tag for the DNG specification version.</summary>
    private const ushort VersionTag = 50_706;

    /// <summary>The tag for the required camera identifier.</summary>
    private const ushort CameraModelTag = 50_708;

    /// <summary>The tag for the active sensor edges.</summary>
    private const ushort ActiveAreaTag = 50_829;

    /// <summary>The field count of the two rendered pixels.</summary>
    private const int PreviewByteCount = 6;

    /// <summary>The root directory field count.</summary>
    private const ushort RootFields = 13;

    /// <summary>The raw directory field count.</summary>
    private const ushort RawFields = 13;

    /// <summary>Gets the two packed rows, including separate four-bit row padding.</summary>
    private static ReadOnlySpan<byte> PackedRaw => [0x12, 0x3A, 0xBC, 0xFF, 0xF0, 0x00, 0x00, 0x01, 0x80, 0x00];

    /// <summary>Gets a JPEG frame with shape 1 by 3 by 2 and six reconstructed 12-bit samples of 2048.</summary>
    private static ReadOnlySpan<byte> LosslessRaw =>
    [
        0xFF, 0xD8,
        0xFF, 0xC4, 0x00, 0x14, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0xC3, 0x00, 0x0E, 0x0C, 0x00, 0x03, 0x00, 0x01, 0x02, 0x01, 0x11, 0x00, 0x02, 0x11, 0x00,
        0xFF, 0xDA, 0x00, 0x0A, 0x02, 0x01, 0x00, 0x02, 0x00, 0x01, 0x00, 0x00,
        0x03, 0xFF, 0xD9
    ];

    /// <summary>Builds a 12-bit colour filter array image and a rendered red-green-blue preview.</summary>
    /// <param name="littleEndian">Whether TIFF integers are stored little-endian.</param>
    /// <param name="bigTiff">Whether offsets are 64-bit.</param>
    /// <param name="losslessJpeg">Whether to encode the raw strip with lossless JPEG.</param>
    /// <returns>The encoded Digital Negative fixture.</returns>
    internal static byte[] Create(bool littleEndian, bool bigTiff, bool losslessJpeg)
    {
        const ushort JpegCompression = 7;
        return Build(
            new(Width, Height, PackedDepth),
            littleEndian,
            bigTiff,
            losslessJpeg ? JpegCompression : (ushort)1,
            losslessJpeg ? LosslessRaw : PackedRaw);
    }

    /// <summary>Builds a large byte-aligned colour filter array image for repeated decoder measurements.</summary>
    /// <param name="width">The number of columns.</param>
    /// <param name="height">The number of rows.</param>
    /// <returns>The encoded Digital Negative fixture.</returns>
    internal static byte[] CreateByteImage(int width, int height)
    {
        var samples = new byte[width * height];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (byte)index;
        }

        return Build(new(width, height, ByteDepth), true, false, 1, samples);
    }

    /// <summary>Writes the root preview directory and its full-resolution raw SubIFD.</summary>
    /// <param name="image">The stored raw dimensions and sample precision.</param>
    /// <param name="littleEndian">Whether TIFF integers are little-endian.</param>
    /// <param name="bigTiff">Whether to use 64-bit TIFF offsets.</param>
    /// <param name="compression">The compression code for the raw strip.</param>
    /// <param name="raw">The encoded raw strip.</param>
    /// <returns>A complete DNG with a red-green-blue thumbnail and a colour filter array raw image.</returns>
    private static byte[] Build(WidthHeightDepth image, bool littleEndian, bool bigTiff, ushort compression, ReadOnlySpan<byte> raw)
    {
        var layout = new FixtureLayout(littleEndian, bigTiff);
        const int CameraBytes = 10;
        const int AreaBytes = 4 * sizeof(ushort);
        var rawImageFileDirectory = layout.HeaderBytes + layout.DirectoryBytes(RootFields);
        var previewOffset = rawImageFileDirectory + layout.DirectoryBytes(RawFields);
        var cameraOffset = previewOffset + PreviewByteCount;
        var areaOffset = cameraOffset + CameraBytes;
        var rawOffset = areaOffset + AreaBytes;
        var encoded = new byte[rawOffset + raw.Length];
        layout.WriteHeader(encoded);
        WriteRoot(encoded, layout, rawImageFileDirectory, previewOffset, cameraOffset);
        WriteRaw(encoded, layout, image, compression, new(rawImageFileDirectory, rawOffset, raw.Length, areaOffset));
        ReadOnlySpan<byte> preview = [0x10, 0x20, 0x30, 0x40, 0x50, 0x60];
        preview.CopyTo(encoded.AsSpan(previewOffset));
        "Test DNG!\0"u8.CopyTo(encoded.AsSpan(cameraOffset));
        WriteArea(encoded.AsSpan(areaOffset, AreaBytes), layout, image);
        raw.CopyTo(encoded.AsSpan(rawOffset));
        return encoded;
    }

    /// <summary>Writes the thumbnail fields, including the raw directory pointer.</summary>
    /// <param name="encoded">The fixture under construction.</param>
    /// <param name="layout">The TIFF byte order and integer widths.</param>
    /// <param name="rawImageFileDirectory">The file offset of the raw directory.</param>
    /// <param name="previewOffset">The file offset of the thumbnail pixels.</param>
    /// <param name="cameraOffset">The file offset of the camera identifier.</param>
    private static void WriteRoot(byte[] encoded, FixtureLayout layout, int rawImageFileDirectory, int previewOffset, int cameraOffset)
    {
        const ushort PreviewWidth = 2;
        const ushort RedGreenBluePhotometric = 2;
        const ushort RedGreenBlueChannels = 3;
        const ushort Orientation = 6;
        const ushort Ascii = 2;
        const byte VersionMinor = 6;
        const uint CameraBytes = 10;
        var entry = layout.BeginDirectory(encoded, layout.HeaderBytes, RootFields);
        layout.WriteScalar(ref entry, NewSubfileTypeTag, Long, 1);
        layout.WriteScalar(ref entry, WidthTag, Short, PreviewWidth);
        layout.WriteScalar(ref entry, HeightTag, Short, 1);
        layout.WriteScalar(ref entry, BitsPerSampleTag, Short, ByteDepth);
        layout.WriteScalar(ref entry, CompressionTag, Short, 1);
        layout.WriteScalar(ref entry, PhotometricTag, Short, RedGreenBluePhotometric);
        layout.WriteScalar(ref entry, StripOffsetsTag, Long, (uint)previewOffset);
        layout.WriteScalar(ref entry, OrientationTag, Short, Orientation);
        layout.WriteScalar(ref entry, SamplesPerPixelTag, Short, RedGreenBlueChannels);
        layout.WriteScalar(ref entry, StripByteCountsTag, Long, PreviewByteCount);
        layout.WriteScalar(ref entry, SubImageFileDirectoriesTag, layout.ImageFileDirectoryType, (uint)rawImageFileDirectory);
        layout.WriteBytes(ref entry, VersionTag, Byte, sizeof(uint), [1, VersionMinor, 0, 0]);
        layout.WriteOffset(ref entry, CameraModelTag, Ascii, CameraBytes, (uint)cameraOffset);
    }

    /// <summary>Writes colour filter array raw directory fields and the stored active boundaries.</summary>
    /// <param name="encoded">The fixture under construction.</param>
    /// <param name="layout">The TIFF byte order and integer widths.</param>
    /// <param name="image">The stored raw dimensions and sample precision.</param>
    /// <param name="compression">The compression code for the raw strip.</param>
    /// <param name="locations">The raw directory, strip and active area locations.</param>
    private static void WriteRaw(byte[] encoded, FixtureLayout layout, WidthHeightDepth image, ushort compression, RawLocations locations)
    {
        const ushort BayerRepeat = 2;
        const uint RepeatDimensions = 2;
        const byte BluePlane = 2;
        var entry = layout.BeginDirectory(encoded, locations.Directory, RawFields);
        layout.WriteScalar(ref entry, NewSubfileTypeTag, Long, 0);
        layout.WriteScalar(ref entry, WidthTag, Long, (uint)image.Width);
        layout.WriteScalar(ref entry, HeightTag, Long, (uint)image.Height);
        layout.WriteScalar(ref entry, BitsPerSampleTag, Short, (uint)image.Depth);
        layout.WriteScalar(ref entry, CompressionTag, Short, compression);
        layout.WriteScalar(ref entry, PhotometricTag, Short, ColorFilterArray);
        layout.WriteScalar(ref entry, StripOffsetsTag, layout.SizeType, (uint)locations.Strip);
        layout.WriteScalar(ref entry, SamplesPerPixelTag, Short, 1);
        layout.WriteScalar(ref entry, RowsPerStripTag, Long, (uint)image.Height);
        layout.WriteScalar(ref entry, StripByteCountsTag, Long, (uint)locations.StripByteCount);
        Span<byte> repeats = stackalloc byte[sizeof(uint)];
        layout.Write16(repeats, BayerRepeat);
        layout.Write16(repeats[sizeof(ushort)..], BayerRepeat);
        layout.WriteBytes(ref entry, ColorFilterArrayRepeatTag, Short, RepeatDimensions, repeats);
        layout.WriteBytes(ref entry, ColorFilterArrayPatternTag, Byte, sizeof(uint), [0, 1, 1, BluePlane]);
        WriteActiveField(layout, ref entry, image, locations.ActiveArea);
    }

    /// <summary>Writes the active area in the BigTIFF inline slot or through a classic TIFF offset.</summary>
    /// <param name="layout">The TIFF byte order and integer widths.</param>
    /// <param name="entry">The remaining encoded directory entries, advanced by one field.</param>
    /// <param name="image">The raw sensor dimensions.</param>
    /// <param name="areaOffset">The file offset of the active edges for classic TIFF.</param>
    private static void WriteActiveField(FixtureLayout layout, ref Span<byte> entry, WidthHeightDepth image, int areaOffset)
    {
        const int ActiveCount = 4;
        if (layout.BigTiff)
        {
            Span<byte> area = stackalloc byte[sizeof(ulong)];
            WriteArea(area, layout, image);
            layout.WriteBytes(ref entry, ActiveAreaTag, Short, ActiveCount, area);
            return;
        }

        layout.WriteOffset(ref entry, ActiveAreaTag, Short, ActiveCount, (uint)areaOffset);
    }

    /// <summary>Writes the top, left, bottom and right edges of the active image.</summary>
    /// <param name="area">The eight output bytes for four unsigned short coordinates.</param>
    /// <param name="layout">The TIFF byte order.</param>
    /// <param name="image">The stored raw image size.</param>
    private static void WriteArea(Span<byte> area, FixtureLayout layout, WidthHeightDepth image)
    {
        const int RightOffset = sizeof(uint) + sizeof(ushort);
        layout.Write16(area, 0);
        layout.Write16(area[sizeof(ushort)..], 1);
        layout.Write16(area[sizeof(uint)..], (ushort)image.Height);
        layout.Write16(area[RightOffset..], (ushort)image.Width);
    }

    /// <summary>The raw frame size and precision used by the fixture writer.</summary>
    /// <param name="Width">The stored columns.</param>
    /// <param name="Height">The stored rows.</param>
    /// <param name="Depth">The stored precision.</param>
    private readonly record struct WidthHeightDepth(int Width, int Height, int Depth);

    /// <summary>The raw TIFF directory and its associated data ranges.</summary>
    /// <param name="Directory">The file offset of the raw directory.</param>
    /// <param name="Strip">The file offset of the raw strip.</param>
    /// <param name="StripByteCount">The encoded byte count of the raw strip.</param>
    /// <param name="ActiveArea">The file offset of the classic TIFF active area coordinates.</param>
    private readonly record struct RawLocations(int Directory, int Strip, int StripByteCount, int ActiveArea);

    /// <summary>The TIFF offsets and directory field encoding used by the fixture writer.</summary>
    /// <param name="LittleEndian">Whether numbers are written little-endian.</param>
    /// <param name="BigTiff">Whether TIFF offsets are 64-bit.</param>
    private readonly record struct FixtureLayout(bool LittleEndian, bool BigTiff)
    {
        /// <summary>The classic TIFF format code.</summary>
        private const ushort ClassicMagic = 42;

        /// <summary>The BigTIFF format code.</summary>
        private const ushort BigMagic = 43;

        /// <summary>The size of one classic TIFF directory entry in bytes.</summary>
        private const int ClassicEntry = 12;

        /// <summary>The size of one BigTIFF directory entry in bytes.</summary>
        private const int BigEntry = 20;

        /// <summary>The classic TIFF directory pointer field code.</summary>
        private const ushort ClassicImageFileDirectory = 13;

        /// <summary>The BigTIFF directory pointer field code.</summary>
        private const ushort BigImageFileDirectory = 18;

        /// <summary>The BigTIFF unsigned long field code.</summary>
        private const ushort BigLong = 16;

        /// <summary>Gets the file header length.</summary>
        internal int HeaderBytes => BigTiff ? sizeof(ulong) + sizeof(ulong) : sizeof(ulong);

        /// <summary>Gets the unsigned size field code.</summary>
        internal ushort SizeType => BigTiff ? BigLong : Long;

        /// <summary>Gets the directory pointer field code.</summary>
        internal ushort ImageFileDirectoryType => BigTiff ? BigImageFileDirectory : ClassicImageFileDirectory;

        /// <summary>Gets the width of the offset slots.</summary>
        private int OffsetBytes => BigTiff ? sizeof(ulong) : sizeof(uint);

        /// <summary>Gets the width of a directory count.</summary>
        private int CountBytes => BigTiff ? sizeof(ulong) : sizeof(ushort);

        /// <summary>Gets the length of a directory entry.</summary>
        private int EntryBytes => BigTiff ? BigEntry : ClassicEntry;

        /// <summary>Calculates directory bytes including its count and next pointer.</summary>
        /// <param name="entries">The number of fields in this directory.</param>
        /// <returns>The complete directory length in bytes.</returns>
        internal int DirectoryBytes(int entries) => CountBytes + (entries * EntryBytes) + OffsetBytes;

        /// <summary>Writes the TIFF signature, magic, and directory offset.</summary>
        /// <param name="encoded">The fixture under construction, starting at the TIFF header.</param>
        internal void WriteHeader(Span<byte> encoded)
        {
            (LittleEndian ? "II"u8 : "MM"u8).CopyTo(encoded);
            Write16(encoded[sizeof(ushort)..], BigTiff ? BigMagic : ClassicMagic);
            if (BigTiff)
            {
                Write16(encoded[sizeof(uint)..], sizeof(ulong));
            }

            WriteNumber(encoded[(HeaderBytes - OffsetBytes)..], OffsetBytes, (uint)HeaderBytes);
        }

        /// <summary>Writes a directory count and returns its entry span.</summary>
        /// <param name="encoded">The complete fixture buffer.</param>
        /// <param name="offset">The file offset of the directory count.</param>
        /// <param name="count">The number of directory fields.</param>
        /// <returns>The buffer starting at the first field.</returns>
        internal Span<byte> BeginDirectory(Span<byte> encoded, int offset, ushort count)
        {
            WriteNumber(encoded[offset..], CountBytes, count);
            return encoded[(offset + CountBytes)..];
        }

        /// <summary>Writes an integral inline field.</summary>
        /// <param name="entries">The remaining directory space, advanced past the field.</param>
        /// <param name="tag">The field identifier.</param>
        /// <param name="type">The TIFF integer type.</param>
        /// <param name="value">The unsigned field value.</param>
        internal void WriteScalar(ref Span<byte> entries, ushort tag, ushort type, uint value)
        {
            var slot = WriteEntry(ref entries, tag, type, 1);
            var size = type switch
            {
                Short => sizeof(ushort),
                BigLong or BigImageFileDirectory => sizeof(ulong),
                _ => sizeof(uint)
            };
            WriteNumber(slot, size, value);
        }

        /// <summary>Writes an inline byte sequence.</summary>
        /// <param name="entries">The remaining directory space, advanced past the field.</param>
        /// <param name="tag">The field identifier.</param>
        /// <param name="type">The TIFF type of each element.</param>
        /// <param name="count">The number of elements represented by the bytes.</param>
        /// <param name="bytes">The already encoded field values.</param>
        internal void WriteBytes(ref Span<byte> entries, ushort tag, ushort type, uint count, scoped ReadOnlySpan<byte> bytes) =>
            bytes.CopyTo(WriteEntry(ref entries, tag, type, count));

        /// <summary>Writes an out-of-line value pointer.</summary>
        /// <param name="entries">The remaining directory space, advanced past the field.</param>
        /// <param name="tag">The field identifier.</param>
        /// <param name="type">The TIFF type of each element.</param>
        /// <param name="count">The number of elements in the out-of-line value.</param>
        /// <param name="value">The file-relative address of the first element.</param>
        internal void WriteOffset(ref Span<byte> entries, ushort tag, ushort type, uint count, uint value) =>
            WriteNumber(WriteEntry(ref entries, tag, type, count), OffsetBytes, value);

        /// <summary>Writes a 16-bit TIFF number.</summary>
        /// <param name="encoded">The bytes starting at the value slot.</param>
        /// <param name="value">The number to encode in file order.</param>
        internal void Write16(Span<byte> encoded, ushort value)
        {
            if (LittleEndian)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(encoded, value);
            }
            else
            {
                BinaryPrimitives.WriteUInt16BigEndian(encoded, value);
            }
        }

        /// <summary>Writes a directory entry prefix and returns its value slot.</summary>
        /// <param name="entries">The remaining directory space, advanced past the field.</param>
        /// <param name="tag">The field identifier.</param>
        /// <param name="type">The TIFF type of each element.</param>
        /// <param name="count">The number of field elements.</param>
        /// <returns>The inline value or out-of-line pointer slot.</returns>
        private Span<byte> WriteEntry(ref Span<byte> entries, ushort tag, ushort type, uint count)
        {
            var entry = entries[..EntryBytes];
            entries = entries[EntryBytes..];
            Write16(entry, tag);
            Write16(entry[sizeof(ushort)..], type);
            WriteNumber(entry[sizeof(uint)..], OffsetBytes, count);
            return entry[^OffsetBytes..];
        }

        /// <summary>Writes a number of the selected width in file byte order.</summary>
        /// <param name="encoded">The bytes starting at the number.</param>
        /// <param name="bytes">The byte width of the encoded field.</param>
        /// <param name="value">The unsigned value to write.</param>
        private void WriteNumber(Span<byte> encoded, int bytes, uint value)
        {
            for (var index = 0; index < bytes; index++)
            {
                encoded[LittleEndian ? index : bytes - index - 1] = (byte)value;
                value >>= ByteDepth;
            }
        }
    }
}
