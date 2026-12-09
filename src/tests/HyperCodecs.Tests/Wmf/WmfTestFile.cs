// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Wmf;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Builds Windows metafiles record by record from the MS-WMF layouts and plays them back.</summary>
internal static class WmfTestFile
{
    /// <summary>The width and height of the default page.</summary>
    internal const int Side = 8;

    /// <summary>The ColorRef of pure red.</summary>
    internal const int RedColor = 0x0000FF;

    /// <summary>The ColorRef of pure green.</summary>
    internal const int GreenColor = 0x00FF00;

    /// <summary>The ColorRef of pure blue.</summary>
    internal const int BlueColor = 0xFF0000;

    /// <summary>The pixel produced by opaque red.</summary>
    internal const uint RedPixel = 0xFF0000FF;

    /// <summary>The pixel produced by opaque green.</summary>
    internal const uint GreenPixel = 0xFF00FF00;

    /// <summary>The pixel produced by opaque blue.</summary>
    internal const uint BluePixel = 0xFFFF0000;

    /// <summary>The pixel produced by the default black pen.</summary>
    internal const uint BlackPixel = 0xFF000000;

    /// <summary>The pixel produced by the default white brush.</summary>
    internal const uint WhitePixel = 0xFFFFFFFF;

    /// <summary>The SetBackgroundColor function.</summary>
    internal const ushort SetBackgroundColor = 0x0201;

    /// <summary>The SetBackgroundMode function.</summary>
    internal const ushort SetBackgroundMode = 0x0102;

    /// <summary>The SetMapMode function.</summary>
    internal const ushort SetMapMode = 0x0103;

    /// <summary>The SetRasterOperation function.</summary>
    internal const ushort SetRasterOperation = 0x0104;

    /// <summary>The SetFillMode function.</summary>
    internal const ushort SetFillMode = 0x0106;

    /// <summary>The SetTextColor function.</summary>
    internal const ushort SetTextColor = 0x0209;

    /// <summary>The SetWindowOrigin function.</summary>
    internal const ushort SetWindowOrigin = 0x020B;

    /// <summary>The SetWindowExtent function.</summary>
    internal const ushort SetWindowExtent = 0x020C;

    /// <summary>The SetViewportOrigin function.</summary>
    internal const ushort SetViewportOrigin = 0x020D;

    /// <summary>The SetViewportExtent function.</summary>
    internal const ushort SetViewportExtent = 0x020E;

    /// <summary>The OffsetWindowOrigin function.</summary>
    internal const ushort OffsetWindowOrigin = 0x020F;

    /// <summary>The OffsetViewportOrigin function.</summary>
    internal const ushort OffsetViewportOrigin = 0x0211;

    /// <summary>The LineTo function.</summary>
    internal const ushort LineTo = 0x0213;

    /// <summary>The MoveTo function.</summary>
    internal const ushort MoveTo = 0x0214;

    /// <summary>The IntersectClip function.</summary>
    internal const ushort IntersectClip = 0x0416;

    /// <summary>The Ellipse function.</summary>
    internal const ushort Ellipse = 0x0418;

    /// <summary>The Rectangle function.</summary>
    internal const ushort Rectangle = 0x041B;

    /// <summary>The Save function.</summary>
    internal const ushort Save = 0x001E;

    /// <summary>The SetPixel function.</summary>
    internal const ushort SetPixel = 0x041F;

    /// <summary>The Polygon function.</summary>
    internal const ushort Polygon = 0x0324;

    /// <summary>The Polyline function.</summary>
    internal const ushort Polyline = 0x0325;

    /// <summary>The Restore function.</summary>
    internal const ushort Restore = 0x0127;

    /// <summary>The SelectObject function.</summary>
    internal const ushort SelectObject = 0x012D;

    /// <summary>The DeleteObject function.</summary>
    internal const ushort DeleteObject = 0x01F0;

    /// <summary>The CreatePen function.</summary>
    internal const ushort CreatePen = 0x02FA;

    /// <summary>The CreateBrush function.</summary>
    internal const ushort CreateBrush = 0x02FC;

    /// <summary>The stock null brush handle.</summary>
    internal const int NullBrush = 0x8005;

    /// <summary>The stock null pen handle.</summary>
    internal const int NullPen = 0x8008;

    /// <summary>The length of the standard header.</summary>
    internal const int HeaderBytes = 18;

    /// <summary>The offset of the metafile size word in the standard header.</summary>
    internal const int SizeOffset = 6;

    /// <summary>The length of the placeable header.</summary>
    internal const int PlaceableBytes = 22;

    /// <summary>The SRCCOPY raster operation.</summary>
    internal const uint SourceCopy = 0x00CC0020;

    /// <summary>The number of bytes in a BITMAPINFOHEADER.</summary>
    internal const int BitmapHeaderBytes = 40;

    /// <summary>The Aldus placeable signature.</summary>
    private const uint PlaceableSignature = 0x9AC6CDD7;

    /// <summary>The disk metafile type.</summary>
    private const int DiskType = 0x0001;

    /// <summary>The number of header words.</summary>
    private const int HeaderWords = 0x09;

    /// <summary>The version with bitmap support.</summary>
    private const int Version = 0x0300;

    /// <summary>The offset of the object count in the standard header.</summary>
    private const int ObjectCountOffset = 10;

    /// <summary>The offset of the version in the standard header.</summary>
    private const int VersionOffset = 4;

    /// <summary>The offset of the largest record size in the standard header.</summary>
    private const int LargestRecordOffset = 12;

    /// <summary>The offset of the frame in the placeable header.</summary>
    private const int FrameOffset = 6;

    /// <summary>The offset of the units per inch in the placeable header.</summary>
    private const int UnitsOffset = 14;

    /// <summary>The offset of the reserved word in the placeable header.</summary>
    private const int ReservedOffset = 16;

    /// <summary>The offset of the checksum in the placeable header.</summary>
    private const int ChecksumOffset = 20;

    /// <summary>The length of the prefix of a record.</summary>
    private const int RecordPrefixBytes = 6;

    /// <summary>Encodes 16-bit words in little-endian order.</summary>
    /// <param name="values">The words, truncated to 16 bits.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Words(params int[] values)
    {
        var bytes = new byte[values.Length * sizeof(ushort)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(index * sizeof(ushort)), (ushort)values[index]);
        }

        return bytes;
    }

    /// <summary>Builds a record whose operands are 16-bit words.</summary>
    /// <param name="function">The function word.</param>
    /// <param name="words">The operands.</param>
    /// <returns>The record.</returns>
    internal static byte[] Record(ushort function, params int[] words) => Record(function, Words(words));

    /// <summary>Builds a record from raw operand bytes.</summary>
    /// <param name="function">The function word.</param>
    /// <param name="parameters">The operand bytes, a whole number of words.</param>
    /// <returns>The record.</returns>
    internal static byte[] Record(ushort function, byte[] parameters)
    {
        var record = new byte[RecordPrefixBytes + parameters.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(record, (uint)(record.Length / sizeof(ushort)));
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(sizeof(uint)), function);
        parameters.CopyTo(record, RecordPrefixBytes);
        return record;
    }

    /// <summary>Builds the end record.</summary>
    /// <returns>The record.</returns>
    internal static byte[] End() => Record(0);

    /// <summary>Builds a pen with a style, width and color.</summary>
    /// <param name="style">The pen style.</param>
    /// <param name="width">The pen width.</param>
    /// <param name="color">The ColorRef.</param>
    /// <returns>The record.</returns>
    internal static byte[] Pen(int style, int width, int color) => Record(CreatePen, style, width, 0, color & 0xFFFF, color >> 0x10);

    /// <summary>Builds a brush with a style and color.</summary>
    /// <param name="style">The brush style.</param>
    /// <param name="color">The ColorRef.</param>
    /// <returns>The record.</returns>
    internal static byte[] Brush(int style, int color) => Record(CreateBrush, style, color & 0xFFFF, color >> 0x10, 0);

    /// <summary>Builds a rectangle record from edges.</summary>
    /// <param name="function">The rectangle or ellipse function.</param>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The exclusive right edge.</param>
    /// <param name="bottom">The exclusive bottom edge.</param>
    /// <returns>The record.</returns>
    internal static byte[] Shape(ushort function, int left, int top, int right, int bottom) => Record(function, bottom, right, top, left);

    /// <summary>Builds a line from the current position.</summary>
    /// <param name="x">The end column.</param>
    /// <param name="y">The end row.</param>
    /// <returns>The record.</returns>
    internal static byte[] Line(int x, int y) => Record(LineTo, y, x);

    /// <summary>Builds a move to a point.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The record.</returns>
    internal static byte[] Move(int x, int y) => Record(MoveTo, y, x);

    /// <summary>Builds a polygon or polyline.</summary>
    /// <param name="function">The polygon or polyline function.</param>
    /// <param name="points">The coordinates as x then y for each point.</param>
    /// <returns>The record.</returns>
    internal static byte[] Points(ushort function, params int[] points) => Record(function, [.. Words(points.Length / 0x02), .. Words(points)]);

    /// <summary>Builds a pixel record.</summary>
    /// <param name="color">The ColorRef.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The record.</returns>
    internal static byte[] Pixel(int color, int x, int y) => Record(SetPixel, color & 0xFFFF, color >> 0x10, y, x);

    /// <summary>Builds a window extent record.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The record.</returns>
    internal static byte[] WindowExtent(int width, int height) => Record(SetWindowExtent, height, width);

    /// <summary>Wraps a body in a standard header.</summary>
    /// <param name="objectCount">The declared size of the object table.</param>
    /// <param name="body">The records, including any end record.</param>
    /// <returns>The file.</returns>
    internal static byte[] Assemble(int objectCount, byte[] body)
    {
        var file = new byte[HeaderBytes + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(file, DiskType);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(sizeof(ushort)), HeaderWords);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(VersionOffset), Version);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(SizeOffset), (uint)(file.Length / sizeof(ushort)));
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(ObjectCountOffset), (ushort)objectCount);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(LargestRecordOffset), (uint)(file.Length / sizeof(ushort)));
        body.CopyTo(file, HeaderBytes);
        return file;
    }

    /// <summary>Builds a standard file from records and an end record.</summary>
    /// <param name="objectCount">The declared size of the object table.</param>
    /// <param name="records">The records.</param>
    /// <returns>The file.</returns>
    internal static byte[] Create(int objectCount, params byte[][] records) => Assemble(objectCount, [.. records.SelectMany(static record => record), .. End()]);

    /// <summary>Builds a file whose window is the default page and whose object table has four slots.</summary>
    /// <param name="records">The records.</param>
    /// <returns>The file.</returns>
    internal static byte[] Simple(params byte[][] records) => Create(0x04, [WindowExtent(Side, Side), .. records]);

    /// <summary>Builds a placeable header.</summary>
    /// <param name="left">The frame left edge.</param>
    /// <param name="top">The frame top edge.</param>
    /// <param name="right">The frame right edge.</param>
    /// <param name="bottom">The frame bottom edge.</param>
    /// <param name="units">The units per inch.</param>
    /// <param name="reserved">The reserved word.</param>
    /// <returns>The header with a valid checksum.</returns>
    internal static byte[] PlaceableHeader(int left, int top, int right, int bottom, int units, uint reserved)
    {
        var header = new byte[PlaceableBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(header, PlaceableSignature);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(FrameOffset), (short)left);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(FrameOffset + sizeof(short)), (short)top);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(FrameOffset + (sizeof(short) * 0x02)), (short)right);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(FrameOffset + (sizeof(short) * 0x03)), (short)bottom);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(UnitsOffset), (ushort)units);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(ReservedOffset), reserved);
        ushort checksum = 0;
        for (var offset = 0; offset < ChecksumOffset; offset += sizeof(ushort))
        {
            checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(offset));
        }

        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(ChecksumOffset), checksum);
        return header;
    }

    /// <summary>Builds a bitmap header and pixels.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The signed height.</param>
    /// <param name="depth">The bits per pixel.</param>
    /// <param name="pixels">The pixel bytes.</param>
    /// <returns>The packed bitmap.</returns>
    internal static byte[] Bitmap(int width, int height, int depth, byte[] pixels)
    {
        var bitmap = new byte[BitmapHeaderBytes + pixels.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bitmap, BitmapHeaderBytes);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap.AsSpan(sizeof(uint)), width);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap.AsSpan(sizeof(uint) + sizeof(int)), height);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap.AsSpan(sizeof(uint) + (sizeof(int) * 0x02)), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap.AsSpan(sizeof(uint) + (sizeof(int) * 0x02) + sizeof(ushort)), (ushort)depth);
        pixels.CopyTo(bitmap, BitmapHeaderBytes);
        return bitmap;
    }

    /// <summary>Builds a bitmap transfer record.</summary>
    /// <param name="rasterOperation">The raster operation.</param>
    /// <param name="source">The source width, height, left and top.</param>
    /// <param name="destination">The destination left, top, width and height.</param>
    /// <param name="bitmap">The packed bitmap.</param>
    /// <returns>The record.</returns>
    internal static byte[] Stretch(uint rasterOperation, int[] source, int[] destination, byte[] bitmap)
    {
        var operands = new byte[(sizeof(uint) + sizeof(ushort)) + (sizeof(ushort) * 0x08)];
        BinaryPrimitives.WriteUInt32LittleEndian(operands, rasterOperation);
        Words(source[1], source[0], source[0x03], source[0x02], destination[0x03], destination[0x02], destination[1], destination[0]).CopyTo(operands, sizeof(uint) + sizeof(ushort));
        return Record(0x0F43, [.. operands, .. bitmap]);
    }

    /// <summary>Renders a file to the requested size.</summary>
    /// <param name="file">The metafile.</param>
    /// <param name="width">The output width.</param>
    /// <param name="height">The output height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The RGBA bytes.</returns>
    internal static byte[] Render(byte[] file, int width, int height, CancellationToken cancellationToken)
    {
        var pixels = new byte[new ImageSize(width, height).RedGreenBlueAlphaByteCount];
        WmfImage.RenderRedGreenBlueAlpha32(file, width, height, pixels, cancellationToken);
        return pixels;
    }

    /// <summary>Renders a file to the default page.</summary>
    /// <param name="file">The metafile.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The RGBA bytes.</returns>
    internal static byte[] Render(byte[] file, CancellationToken cancellationToken) => Render(file, Side, Side, cancellationToken);

    /// <summary>Reads one pixel of a rendered page.</summary>
    /// <param name="pixels">The RGBA bytes.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="width">The page width.</param>
    /// <returns>The pixel with its red channel in the lowest byte.</returns>
    internal static uint At(byte[] pixels, int x, int y, int width) => BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(((y * width) + x) * ImageSize.PixelBytes));

    /// <summary>Reads one pixel of a default page.</summary>
    /// <param name="pixels">The RGBA bytes.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The pixel.</returns>
    internal static uint At(byte[] pixels, int x, int y) => At(pixels, x, y, Side);

    /// <summary>Counts the pixels that are not transparent.</summary>
    /// <param name="pixels">The RGBA bytes.</param>
    /// <returns>The number of painted pixels.</returns>
    internal static int Painted(byte[] pixels)
    {
        var count = 0;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(offset)) != 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Replaces a 16-bit word in a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The byte offset.</param>
    /// <param name="value">The new word.</param>
    /// <returns>The changed copy.</returns>
    internal static byte[] With(byte[] file, int offset, int value)
    {
        var copy = file.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(copy.AsSpan(offset), (ushort)value);
        return copy;
    }

    /// <summary>Replaces a 32-bit word in a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The byte offset.</param>
    /// <param name="value">The new word.</param>
    /// <returns>The changed copy.</returns>
    internal static byte[] WithLong(byte[] file, int offset, uint value)
    {
        var copy = file.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }
}
