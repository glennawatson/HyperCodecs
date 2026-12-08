// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Builds small EMF files that carry EMF+ records, from the layouts in MS-EMF and MS-EMFPLUS.</summary>
internal static class EmfPlusTestFile
{
    /// <summary>The width and height of the sample output.</summary>
    internal const int Side = 0x08;

    /// <summary>The graphics version of a GDI+ 1.0 file.</summary>
    internal const uint VersionOne = 0xDBC01001;

    /// <summary>The graphics version of a GDI+ 1.1 file.</summary>
    internal const uint VersionTwo = 0xDBC01002;

    /// <summary>The EMF+ record type of the header.</summary>
    internal const ushort HeaderType = 0x4001;

    /// <summary>The EMF+ record type of the end marker.</summary>
    internal const ushort EndType = 0x4002;

    /// <summary>The EMF+ record type of a private comment.</summary>
    internal const ushort CommentType = 0x4003;

    /// <summary>The EMF+ record type of an object definition.</summary>
    internal const ushort ObjectType = 0x4008;

    /// <summary>The EMF+ record type of a clear.</summary>
    internal const ushort ClearType = 0x4009;

    /// <summary>The EMF+ record type of FillRects.</summary>
    internal const ushort FillRectanglesType = 0x400A;

    /// <summary>The EMF+ record type of DrawRects.</summary>
    internal const ushort DrawRectanglesType = 0x400B;

    /// <summary>The EMF+ record type of FillEllipse.</summary>
    internal const ushort FillEllipseType = 0x400E;

    /// <summary>The EMF+ record type of DrawImage.</summary>
    internal const ushort DrawImageType = 0x401A;

    /// <summary>The EMF+ record type of SetInterpolationMode.</summary>
    internal const ushort SetInterpolationType = 0x4021;

    /// <summary>The EMF+ record type of SetPixelOffsetMode.</summary>
    internal const ushort SetPixelOffsetType = 0x4022;

    /// <summary>The EMF+ record type of SetCompositingMode.</summary>
    internal const ushort SetCompositingType = 0x4023;

    /// <summary>The EMF+ record type of SetWorldTransform.</summary>
    internal const ushort SetWorldType = 0x402A;

    /// <summary>The EMF+ record type of ResetWorldTransform.</summary>
    internal const ushort ResetWorldType = 0x402B;

    /// <summary>The EMF+ record type of MultiplyWorldTransform.</summary>
    internal const ushort MultiplyWorldType = 0x402C;

    /// <summary>The EMF+ record type of TranslateWorldTransform.</summary>
    internal const ushort TranslateWorldType = 0x402D;

    /// <summary>The EMF+ record type of ScaleWorldTransform.</summary>
    internal const ushort ScaleWorldType = 0x402E;

    /// <summary>The EMF+ record type of RotateWorldTransform.</summary>
    internal const ushort RotateWorldType = 0x402F;

    /// <summary>The EMF+ record type of SetPageTransform.</summary>
    internal const ushort SetPageType = 0x4030;

    /// <summary>The flag that carries a literal color instead of a brush number.</summary>
    internal const ushort SolidColorFlag = 0x8000;

    /// <summary>The flag that selects signed 16-bit rectangle coordinates.</summary>
    internal const ushort CompressedFlag = 0x4000;

    /// <summary>The flag that multiplies the world transform on the right.</summary>
    internal const ushort AppendFlag = 0x2000;

    /// <summary>The object flags of a brush.</summary>
    internal const ushort BrushObjectFlag = 0x0100;

    /// <summary>The object flags of an image.</summary>
    internal const ushort ImageObjectFlag = 0x0500;

    /// <summary>The object flags of image attributes.</summary>
    internal const ushort AttributesObjectFlag = 0x0800;

    /// <summary>Opaque red in the EMF+ alpha, red, green, blue order.</summary>
    internal const uint RedArgb = 0xFFFF0000;

    /// <summary>Opaque blue in the EMF+ alpha, red, green, blue order.</summary>
    internal const uint BlueArgb = 0xFF0000FF;

    /// <summary>Opaque red as a packed output pixel.</summary>
    internal const uint RedPixel = 0xFF0000FF;

    /// <summary>Opaque blue as a packed output pixel.</summary>
    internal const uint BluePixel = 0xFFFF0000;

    /// <summary>The length of an EMF record header.</summary>
    private const int EmfRecordHeader = 0x08;

    /// <summary>The length of an EMF+ record header.</summary>
    private const int PlusRecordHeader = 0x0C;

    /// <summary>The length of the base EMF header.</summary>
    private const int EmfHeaderLength = 0x58;

    /// <summary>The identifier that marks an EMF comment as EMF+.</summary>
    private const uint PlusIdentifier = 0x2B464D45;

    /// <summary>The EMF comment record type.</summary>
    private const uint EmfComment = 0x46;

    /// <summary>The EMF end record type.</summary>
    private const uint EmfEnd = 0x0E;

    /// <summary>The EMF signature.</summary>
    private const uint EmfSignature = 0x464D4520;

    /// <summary>Creates a little-endian byte array of 32-bit words.</summary>
    /// <param name="words">The words.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Words(params uint[] words)
    {
        var bytes = new byte[words.Length * sizeof(uint)];
        for (var index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(index * sizeof(uint)), words[index]);
        }

        return bytes;
    }

    /// <summary>Creates a little-endian byte array of single-precision values.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Floats(params float[] values) => Words([.. values.Select(BitConverter.SingleToUInt32Bits)]);

    /// <summary>Creates a little-endian byte array of signed 16-bit values.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Shorts(params short[] values)
    {
        var bytes = new byte[values.Length * sizeof(short)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index * sizeof(short)), values[index]);
        }

        return bytes;
    }

    /// <summary>Creates an EMF+ record whose payload is the given bytes.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="flags">The record flags.</param>
    /// <param name="data">The payload.</param>
    /// <returns>The record.</returns>
    internal static byte[] Record(ushort type, ushort flags, byte[] data)
    {
        var record = new byte[PlusRecordHeader + data.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(record, type);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(sizeof(ushort)), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(sizeof(uint)), (uint)record.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(sizeof(uint) + sizeof(uint)), (uint)data.Length);
        data.CopyTo(record, PlusRecordHeader);
        return record;
    }

    /// <summary>Creates an EMF+ record with no payload.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="flags">The record flags.</param>
    /// <returns>The record.</returns>
    internal static byte[] Record(ushort type, ushort flags = 0) => Record(type, flags, []);

    /// <summary>Creates an EMF+ header record.</summary>
    /// <param name="version">The graphics version.</param>
    /// <param name="dotsPerInch">The horizontal and vertical resolution.</param>
    /// <returns>The record.</returns>
    internal static byte[] Header(uint version = VersionOne, uint dotsPerInch = 0x60) => Record(HeaderType, 0, Words(version, 1, dotsPerInch, dotsPerInch));

    /// <summary>Creates a fill record for one or more rectangles stored as left, top, width and height floats.</summary>
    /// <param name="flags">The record flags.</param>
    /// <param name="colorOrBrush">The color or brush number.</param>
    /// <param name="rectangles">The coordinates, four per rectangle.</param>
    /// <returns>The record.</returns>
    internal static byte[] Fill(ushort flags, uint colorOrBrush, params float[] rectangles) =>
        Record(FillRectanglesType, flags, [.. Words(colorOrBrush, (uint)(rectangles.Length / 0x04)), .. Floats(rectangles)]);

    /// <summary>Creates a solid-color fill of one rectangle.</summary>
    /// <param name="color">The color.</param>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The record.</returns>
    internal static byte[] Rectangle(uint color, float left, float top, float width, float height) =>
        Fill(SolidColorFlag, color, left, top, width, height);

    /// <summary>Creates a solid-color ellipse fill.</summary>
    /// <param name="color">The color.</param>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The record.</returns>
    internal static byte[] Ellipse(uint color, float left, float top, float width, float height) =>
        Record(FillEllipseType, SolidColorFlag, [.. Words(color), .. Floats(left, top, width, height)]);

    /// <summary>Creates a solid brush object.</summary>
    /// <param name="slot">The object table slot.</param>
    /// <param name="color">The brush color.</param>
    /// <returns>The record.</returns>
    internal static byte[] SolidBrush(int slot, uint color) => Record(ObjectType, (ushort)(BrushObjectFlag | slot), Words(VersionOne, 0, color));

    /// <summary>Creates an EMF record from its type and payload.</summary>
    /// <param name="type">The EMF record type.</param>
    /// <param name="payload">The bytes after the size field.</param>
    /// <returns>The record.</returns>
    internal static byte[] EmfRecord(uint type, byte[] payload)
    {
        var record = new byte[EmfRecordHeader + payload.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(record, type);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(sizeof(uint)), (uint)record.Length);
        payload.CopyTo(record, EmfRecordHeader);
        return record;
    }

    /// <summary>Creates an EMF comment that carries EMF+ records.</summary>
    /// <param name="records">The EMF+ records.</param>
    /// <returns>The comment record.</returns>
    internal static byte[] Comment(params byte[][] records)
    {
        var content = new List<byte>(Words(PlusIdentifier));
        foreach (var record in records)
        {
            content.AddRange(record);
        }

        var length = content.Count;
        while (content.Count % sizeof(uint) != 0)
        {
            content.Add(0);
        }

        return EmfRecord(EmfComment, [.. Words((uint)length), .. content]);
    }

    /// <summary>Creates the EMF end record.</summary>
    /// <returns>The record.</returns>
    internal static byte[] End() => EmfRecord(EmfEnd, Words(0, 0x10, 0x14));

    /// <summary>Creates a file from an EMF header and the given records.</summary>
    /// <param name="width">The inclusive device width.</param>
    /// <param name="height">The inclusive device height.</param>
    /// <param name="records">The EMF records after the header.</param>
    /// <returns>The file.</returns>
    internal static byte[] Create(int width, int height, params byte[][] records)
    {
        var length = EmfHeaderLength + records.Sum(static record => record.Length);
        var file = new byte[length];
        ReadOnlySpan<uint> header =
        [
            1, EmfHeaderLength, 0, 0, (uint)(width - 1), (uint)(height - 1), 0, 0, 0x1A75, 0x13D8, EmfSignature, 0x10000, (uint)length,
            (uint)(records.Length + 1), 1, 0, 0, 0, 0x3C0, 0x2D0, 0xFE, 0xBF,
        ];
        for (var index = 0; index < header.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(index * sizeof(uint)), header[index]);
        }

        var offset = EmfHeaderLength;
        foreach (var record in records)
        {
            record.CopyTo(file, offset);
            offset += record.Length;
        }

        return file;
    }

    /// <summary>Creates a complete file whose single comment holds a header, the given records and the EMF+ end marker.</summary>
    /// <param name="records">The EMF+ records between the header and the end marker.</param>
    /// <returns>The file.</returns>
    internal static byte[] Simple(params byte[][] records) =>
        Create(Side, Side, Comment([Header(), .. records, Record(EndType)]), End());

    /// <summary>Renders a file into packed output pixels.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <param name="side">The output width and height.</param>
    /// <returns>The pixels, row by row.</returns>
    internal static uint[] Render(byte[] file, CancellationToken cancellationToken, int side = Side)
    {
        var pixels = new uint[side * side];
        EmfPlusRenderer.Render(file, new(side, side), MemoryMarshal.AsBytes(pixels.AsSpan()), cancellationToken);
        return pixels;
    }

    /// <summary>Reads one pixel of the sample output.</summary>
    /// <param name="pixels">The rendered pixels.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The packed pixel.</returns>
    internal static uint Pixel(uint[] pixels, int x, int y) => pixels[(y * Side) + x];
}
