// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Builds small enhanced metafiles from the record layouts in MS-EMF.</summary>
internal static class EmfTestFile
{
    /// <summary>The width of the sample page in pixels.</summary>
    internal const int Width = 0x10;

    /// <summary>The height of the sample page in pixels.</summary>
    internal const int Height = 0x0C;

    /// <summary>Opaque red as a packed output pixel.</summary>
    internal const uint Red = 0xFF0000FF;

    /// <summary>Opaque green as a packed output pixel.</summary>
    internal const uint Green = 0xFF00FF00;

    /// <summary>Opaque blue as a packed output pixel.</summary>
    internal const uint Blue = 0xFFFF0000;

    /// <summary>Red as a COLORREF.</summary>
    internal const uint RedReference = 0x0000FF;

    /// <summary>Green as a COLORREF.</summary>
    internal const uint GreenReference = 0x00FF00;

    /// <summary>Blue as a COLORREF.</summary>
    internal const uint BlueReference = 0xFF0000;

    /// <summary>The handle table size used when a test does not choose one.</summary>
    internal const int DefaultHandles = 0x10;

    /// <summary>The record type of the metafile header.</summary>
    internal const uint HeaderType = 0x01;

    /// <summary>The record type of Polygon.</summary>
    internal const uint PolygonType = 0x03;

    /// <summary>The record type of Polyline.</summary>
    internal const uint PolylineType = 0x04;

    /// <summary>The record type of PolylineTo.</summary>
    internal const uint PolylineToType = 0x06;

    /// <summary>The record type of SetWindowExtentEx.</summary>
    internal const uint SetWindowExtentType = 0x09;

    /// <summary>The record type of SetWindowOrgEx.</summary>
    internal const uint SetWindowOriginType = 0x0A;

    /// <summary>The record type of SetViewportExtentEx.</summary>
    internal const uint SetViewportExtentType = 0x0B;

    /// <summary>The record type of SetViewportOrgEx.</summary>
    internal const uint SetViewportOriginType = 0x0C;

    /// <summary>The record type of SetBrushOrgEx.</summary>
    internal const uint SetBrushOriginType = 0x0D;

    /// <summary>The record type of the terminal record.</summary>
    internal const uint EndType = 0x0E;

    /// <summary>The record type of SetPixelV.</summary>
    internal const uint SetPixelType = 0x0F;

    /// <summary>The record type of SetMapMode.</summary>
    internal const uint SetMapModeType = 0x11;

    /// <summary>The record type of SetPolyFillMode.</summary>
    internal const uint SetPolygonFillModeType = 0x13;

    /// <summary>The record type of SetROP2.</summary>
    internal const uint SetRasterModeType = 0x14;

    /// <summary>The record type of MoveToEx.</summary>
    internal const uint MoveToType = 0x1B;

    /// <summary>The record type of IntersectClipRect.</summary>
    internal const uint IntersectClipType = 0x1E;

    /// <summary>The record type of SaveDC.</summary>
    internal const uint SaveType = 0x21;

    /// <summary>The record type of RestoreDC.</summary>
    internal const uint RestoreType = 0x22;

    /// <summary>The record type of SetWorldTransform.</summary>
    internal const uint SetWorldTransformType = 0x23;

    /// <summary>The record type of ModifyWorldTransform.</summary>
    internal const uint ModifyWorldTransformType = 0x24;

    /// <summary>The record type of SelectObject.</summary>
    internal const uint SelectType = 0x25;

    /// <summary>The record type of CreatePen.</summary>
    internal const uint CreatePenType = 0x26;

    /// <summary>The record type of CreateBrushIndirect.</summary>
    internal const uint CreateBrushType = 0x27;

    /// <summary>The record type of DeleteObject.</summary>
    internal const uint DeleteType = 0x28;

    /// <summary>The record type of Ellipse.</summary>
    internal const uint EllipseType = 0x2A;

    /// <summary>The record type of Rectangle.</summary>
    internal const uint RectangleType = 0x2B;

    /// <summary>The record type of RoundRect.</summary>
    internal const uint RoundRectangleType = 0x2C;

    /// <summary>The record type of LineTo.</summary>
    internal const uint LineToType = 0x36;

    /// <summary>The record type of GdiComment.</summary>
    internal const uint CommentType = 0x46;

    /// <summary>The record type of StretchDIBits.</summary>
    internal const uint StretchBitsType = 0x51;

    /// <summary>The record type of Polygon16.</summary>
    internal const uint Polygon16Type = 0x56;

    /// <summary>The record type of Polyline16.</summary>
    internal const uint Polyline16Type = 0x57;

    /// <summary>The record type of PolylineTo16.</summary>
    internal const uint PolylineTo16Type = 0x59;

    /// <summary>The stock handle flag.</summary>
    internal const uint Stock = 0x80000000;

    /// <summary>The offset of the description character count in the header.</summary>
    internal const int DescriptionCountOffset = 0x3C;

    /// <summary>The offset of the description location in the header.</summary>
    internal const int DescriptionOffsetOffset = 0x40;

    /// <summary>The offset of the first coordinate of the device bounds in the header.</summary>
    internal const int BoundsOffset = 0x08;

    /// <summary>The offset of the declared file length in the header.</summary>
    internal const int FileLengthOffset = 0x30;

    /// <summary>The offset of the declared record count in the header.</summary>
    internal const int RecordCountOffset = 0x34;

    /// <summary>The length of the base header.</summary>
    internal const int HeaderLength = 0x58;

    /// <summary>The length of an end record without a palette.</summary>
    internal const uint EndLength = 0x14;

    /// <summary>The signature of an enhanced metafile header.</summary>
    private const uint Signature = 0x464D4520;

    /// <summary>The version of an enhanced metafile header.</summary>
    private const uint Version = 0x10000;

    /// <summary>The length of one record word.</summary>
    private const int WordLength = sizeof(uint);

    /// <summary>Gets the dimensions of the sample page.</summary>
    internal static ImageSize Size => new(Width, Height);

    /// <summary>Creates a record from its type and fields.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="words">The fields following the size field.</param>
    /// <returns>The record bytes.</returns>
    internal static byte[] Record(uint type, params uint[] words)
    {
        var record = new byte[(words.Length + 0x02) * WordLength];
        BinaryPrimitives.WriteUInt32LittleEndian(record, type);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(WordLength), (uint)record.Length);
        for (var index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan((index + 0x02) * WordLength), words[index]);
        }

        return record;
    }

    /// <summary>Creates a solid brush object.</summary>
    /// <param name="handle">The object handle.</param>
    /// <param name="color">The COLORREF.</param>
    /// <returns>The record.</returns>
    internal static byte[] Brush(uint handle, uint color) => Record(CreateBrushType, handle, 0, color, 0);

    /// <summary>Creates a solid pen object.</summary>
    /// <param name="handle">The object handle.</param>
    /// <param name="width">The pen width.</param>
    /// <param name="color">The COLORREF.</param>
    /// <returns>The record.</returns>
    internal static byte[] Pen(uint handle, int width, uint color) => Record(CreatePenType, handle, 0, (uint)width, 0, color);

    /// <summary>Selects a handle or stock object.</summary>
    /// <param name="handle">The handle.</param>
    /// <returns>The record.</returns>
    internal static byte[] Select(uint handle) => Record(SelectType, handle);

    /// <summary>Creates a rectangle record.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <returns>The record.</returns>
    internal static byte[] Rectangle(int left, int top, int right, int bottom) =>
        Record(RectangleType, (uint)left, (uint)top, (uint)right, (uint)bottom);

    /// <summary>Creates a record whose fields are signed values.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="values">The signed fields.</param>
    /// <returns>The record.</returns>
    internal static byte[] Signed(uint type, params int[] values) => Record(type, [.. values.Select(static value => (uint)value)]);

    /// <summary>Creates a record that carries six transform fields and an optional mode.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="mode">The composition mode, or null for SetWorldTransform.</param>
    /// <param name="values">The six transform values in XFORM order.</param>
    /// <returns>The record.</returns>
    internal static byte[] Transform(uint type, uint? mode, params float[] values)
    {
        var words = values.Select(BitConverter.SingleToUInt32Bits).ToList();
        if (mode is { } present)
        {
            words.Add(present);
        }

        return Record(type, [.. words]);
    }

    /// <summary>Creates a point-array record with 32-bit coordinates.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="points">The x and y coordinates in pairs.</param>
    /// <returns>The record.</returns>
    internal static byte[] Points(uint type, params int[] points)
    {
        var words = new List<uint> { 0, 0, 0, 0, (uint)(points.Length / 0x02) };
        words.AddRange(points.Select(static value => (uint)value));
        return Record(type, [.. words]);
    }

    /// <summary>Creates a point-array record with 16-bit coordinates.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="points">The x and y coordinates in pairs.</param>
    /// <returns>The record.</returns>
    internal static byte[] CompactPoints(uint type, params short[] points)
    {
        var words = new List<uint> { 0, 0, 0, 0, (uint)(points.Length / 0x02) };
        for (var index = 0; index < points.Length; index += 0x02)
        {
            words.Add((ushort)points[index] | ((uint)(ushort)points[index + 1] << 0x10));
        }

        return Record(type, [.. words]);
    }

    /// <summary>Creates a BITMAPINFOHEADER with the stated fields.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The signed height.</param>
    /// <param name="bitCount">The bits per pixel.</param>
    /// <param name="compression">The compression mode.</param>
    /// <param name="planes">The plane count.</param>
    /// <param name="size">The declared header size.</param>
    /// <returns>The forty header bytes.</returns>
    internal static byte[] BitmapInfo(int width, int height, ushort bitCount, uint compression = 0, ushort planes = 1, uint size = 0x28)
    {
        var info = new byte[0x28];
        BinaryPrimitives.WriteUInt32LittleEndian(info, size);
        BinaryPrimitives.WriteInt32LittleEndian(info.AsSpan(0x04), width);
        BinaryPrimitives.WriteInt32LittleEndian(info.AsSpan(0x08), height);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(0x0C), planes);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(0x0E), bitCount);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(0x10), compression);
        return info;
    }

    /// <summary>Creates a StretchDIBits record that copies a source rectangle to a destination rectangle.</summary>
    /// <param name="destination">The destination x, y, width and height.</param>
    /// <param name="source">The source x, y, width and height.</param>
    /// <param name="info">The bitmap header bytes.</param>
    /// <param name="bits">The pixel bytes, a multiple of four long.</param>
    /// <param name="usage">The color usage field.</param>
    /// <param name="raster">The raster operation.</param>
    /// <returns>The record.</returns>
    internal static byte[] StretchBits(int[] destination, int[] source, byte[] info, byte[] bits, uint usage = 0, uint raster = 0x00CC0020)
    {
        const uint FixedLength = 0x50;
        var bitsOffset = FixedLength + (uint)info.Length;
        uint[] fields =
        [
            0, 0, 0, 0,
            (uint)destination[0], (uint)destination[1],
            (uint)source[0], (uint)source[1], (uint)source[2], (uint)source[3],
            FixedLength, (uint)info.Length, bitsOffset, (uint)bits.Length,
            usage, raster, (uint)destination[2], (uint)destination[3],
        ];
        var fixedPart = Record(StretchBitsType, fields);
        var record = new byte[bitsOffset + bits.Length];
        fixedPart.CopyTo(record, 0);
        info.CopyTo(record, FixedLength);
        bits.CopyTo(record, bitsOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(WordLength), (uint)record.Length);
        return record;
    }

    /// <summary>Creates a file of the sample size with the default handle table.</summary>
    /// <param name="records">The records between the header and the end record.</param>
    /// <returns>The file.</returns>
    internal static byte[] Create(params byte[][] records) => Create(DefaultHandles, records);

    /// <summary>Creates a file of the sample size with a standard end record.</summary>
    /// <param name="handles">The handle table size.</param>
    /// <param name="records">The records between the header and the end record.</param>
    /// <returns>The file.</returns>
    internal static byte[] Create(int handles, params byte[][] records) =>
        CreateWithEnd(handles, Record(EndType, 0, 0x10, EndLength), records);

    /// <summary>Creates a file whose header carries a UTF-16 description.</summary>
    /// <param name="description">The description text.</param>
    /// <param name="records">The records between the header and the end record.</param>
    /// <returns>The file.</returns>
    internal static byte[] CreateWithDescription(string description, params byte[][] records)
    {
        var text = Encoding.Unicode.GetBytes(description);
        var file = Create(records);
        var padded = (text.Length + WordLength - 1) / WordLength * WordLength;
        var extended = new byte[file.Length + padded];
        file.AsSpan(0, HeaderLength).CopyTo(extended);
        text.CopyTo(extended, HeaderLength);
        file.AsSpan(HeaderLength).CopyTo(extended.AsSpan(HeaderLength + padded));
        BinaryPrimitives.WriteUInt32LittleEndian(extended.AsSpan(WordLength), (uint)(HeaderLength + padded));
        BinaryPrimitives.WriteUInt32LittleEndian(extended.AsSpan(FileLengthOffset), (uint)extended.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(extended.AsSpan(DescriptionCountOffset), (uint)description.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(extended.AsSpan(DescriptionOffsetOffset), HeaderLength);
        return extended;
    }

    /// <summary>Creates a file with a chosen terminal record.</summary>
    /// <param name="handles">The handle table size.</param>
    /// <param name="end">The terminal record.</param>
    /// <param name="records">The records between the header and the terminal record.</param>
    /// <returns>The file.</returns>
    internal static byte[] CreateWithEnd(int handles, byte[] end, params byte[][] records)
    {
        var length = HeaderLength + records.Sum(static record => record.Length) + end.Length;
        var file = new byte[length];
        ReadOnlySpan<uint> header =
        [
            HeaderType, HeaderLength, 0, 0, Width - 1, Height - 1, 0, 0, 0x1A75, 0x13D8, Signature, Version, (uint)length,
            (uint)(records.Length + 0x02), (uint)handles, 0, 0, 0, 0x3C0, 0x2D0, 0xFE, 0xBF,
        ];
        for (var index = 0; index < header.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(index * WordLength), header[index]);
        }

        var offset = HeaderLength;
        foreach (var record in records.Append(end))
        {
            record.CopyTo(file, offset);
            offset += record.Length;
        }

        return file;
    }

    /// <summary>Decodes a file into packed output pixels.</summary>
    /// <param name="file">The metafile.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>The pixels, row by row.</returns>
    internal static uint[] Render(byte[] file, CancellationToken cancellationToken)
    {
        var pixels = new uint[Width * Height];
        _ = EmfImages.Decode(file, MemoryMarshal.AsBytes(pixels.AsSpan()), cancellationToken);
        return pixels;
    }

    /// <summary>Reads one pixel of the sample page.</summary>
    /// <param name="pixels">The rendered pixels.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The packed pixel.</returns>
    internal static uint Pixel(uint[] pixels, int x, int y) => pixels[(y * Width) + x];
}
