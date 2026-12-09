// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Validates and draws the uncompressed ARGB32 bitmap subset.</summary>
internal static class EmfPlusRasterPlayback
{
    /// <summary>The flag that selects signed 16-bit destination coordinates.</summary>
    private const ushort CompressedRectangle = 0x4000;

    /// <summary>The upper byte of an object flag, including the continued-object bit.</summary>
    private const ushort ObjectFlags = 0xFF00;

    /// <summary>Records a validated bitmap position or a bitmap-clamp attributes object.</summary>
    /// <param name="record">The complete object record and its flags.</param>
    /// <param name="source">The source EMF file containing the record.</param>
    /// <returns>The validated table entry.</returns>
    /// <exception cref="NotSupportedException">The object is not a complete supported raster object.</exception>
    internal static EmfPlusRasterObject ReadObject(scoped EmfPlusRecord record, ReadOnlySpan<byte> source) =>
        (record.Flags & ObjectFlags) switch
        {
            EmfPlusRasterFormat.ImageObject => ReadBitmap(record.Data, source),
            EmfPlusRasterFormat.AttributesObject => ReadAttributes(record),
            _ => throw new NotSupportedException("The EMF+ object is continued or uses an unsupported type."),
        };

    /// <summary>Draws a full bitmap using source-copy blending and nearest-neighbor sampling.</summary>
    /// <param name="record">The DrawImage record.</param>
    /// <param name="objects">The shared EMF+ object table.</param>
    /// <param name="source">The validated enclosing EMF file.</param>
    /// <param name="surface">The destination viewport.</param>
    /// <param name="transform">The transform from world to EMF device coordinates.</param>
    /// <param name="cancellationToken">Cancels pixel copying.</param>
    /// <exception cref="InvalidDataException">The drawing refers to an invalid object or source unit.</exception>
    internal static void Draw(
        scoped EmfPlusRecord record,
        ReadOnlySpan<EmfPlusRasterObject> objects,
        ReadOnlySpan<byte> source,
        EmfPlusSurface surface,
        Matrix3x2 transform,
        CancellationToken cancellationToken)
    {
        var compressed = (record.Flags & CompressedRectangle) != 0;
        var rectangleBytes = compressed ? EmfPlusRectangle.CompressedBytes : EmfPlusRectangle.FloatBytes;
        record.RequireSize(EmfPlusRasterFormat.DestinationRectangleOffset + rectangleBytes);
        var index = record.Flags & byte.MaxValue;
        var attributes = BinaryPrimitives.ReadUInt32LittleEndian(record.Data);
        if (index >= objects.Length || attributes >= (uint)objects.Length || !objects[(int)attributes].IsAttributes)
        {
            throw new InvalidDataException("The EMF+ DrawImage record uses an invalid bitmap or attributes object.");
        }

        var bitmap = objects[index];
        var unit = BinaryPrimitives.ReadUInt32LittleEndian(record.Data[sizeof(uint)..]);
        if (bitmap.Size.Width == 0 || unit != EmfPlusRasterFormat.PixelUnit)
        {
            throw new InvalidDataException("The EMF+ DrawImage record requires a bitmap and pixel source units.");
        }

        ValidateRectangles(record.Data, bitmap.Size, compressed, transform);
        surface.CopyBitmap(source.Slice(bitmap.Offset, bitmap.Size.RedGreenBlueAlphaByteCount), bitmap.Size, cancellationToken);
    }

    /// <summary>Reads a tightly packed top-down bitmap and retains its offset instead of copying it.</summary>
    /// <param name="data">The image object payload.</param>
    /// <param name="source">The complete EMF file used to determine the bitmap offset.</param>
    /// <returns>The bitmap position and dimensions.</returns>
    /// <exception cref="InvalidDataException">The bitmap header or data length is invalid.</exception>
    /// <exception cref="NotSupportedException">The image is not an uncompressed bitmap with straight alpha.</exception>
    private static EmfPlusRasterObject ReadBitmap(ReadOnlySpan<byte> data, ReadOnlySpan<byte> source)
    {
        if (data.Length < EmfPlusRasterFormat.BitmapHeaderBytes)
        {
            throw new InvalidDataException("The EMF+ bitmap header is truncated.");
        }

        EmfPlusRecord.ValidateVersion(BinaryPrimitives.ReadUInt32LittleEndian(data));
        if (BinaryPrimitives.ReadUInt32LittleEndian(data[sizeof(uint)..]) != EmfPlusRasterFormat.Bitmap
            || BinaryPrimitives.ReadUInt32LittleEndian(data[EmfPlusRasterFormat.PixelFormatOffset..]) != EmfPlusRasterFormat.AlphaRedGreenBlue32
            || BinaryPrimitives.ReadUInt32LittleEndian(data[EmfPlusRasterFormat.BitmapDataTypeOffset..]) != EmfPlusRasterFormat.RawPixels)
        {
            throw new NotSupportedException("Only uncompressed EMF+ ARGB32 bitmaps are supported.");
        }

        var width = BinaryPrimitives.ReadInt32LittleEndian(data[EmfPlusRasterFormat.WidthOffset..]);
        var height = BinaryPrimitives.ReadInt32LittleEndian(data[EmfPlusRasterFormat.HeightOffset..]);
        var size = new ImageSize(width, height);
        var pixels = data[EmfPlusRasterFormat.BitmapHeaderBytes..];
        var stride = BinaryPrimitives.ReadInt32LittleEndian(data[EmfPlusRasterFormat.StrideOffset..]);
        if (pixels.Length != size.RedGreenBlueAlphaByteCount || stride != width * ImageSize.PixelBytes || !source.Overlaps(pixels, out var offset))
        {
            throw new InvalidDataException("The EMF+ bitmap pixel length or stride is invalid.");
        }

        return new(offset, size, IsAttributes: false);
    }

    /// <summary>Validates the bitmap-clamp attributes used while drawing the raster.</summary>
    /// <param name="record">The image attributes object record.</param>
    /// <returns>The validated image attributes marker.</returns>
    /// <exception cref="NotSupportedException">The wrap mode or clamping operation is unsupported.</exception>
    private static EmfPlusRasterObject ReadAttributes(scoped EmfPlusRecord record)
    {
        record.RequireSize(EmfPlusRasterFormat.AttributesBytes);
        EmfPlusRecord.ValidateVersion(BinaryPrimitives.ReadUInt32LittleEndian(record.Data));
        var wrapMode = BinaryPrimitives.ReadUInt32LittleEndian(record.Data[EmfPlusRasterFormat.WrapModeOffset..]);
        var clamp = BinaryPrimitives.ReadUInt32LittleEndian(record.Data[EmfPlusRasterFormat.ClampOptionOffset..]);
        if (wrapMode != EmfPlusRasterFormat.WrapClamp || clamp != EmfPlusRasterFormat.BitmapClamp)
        {
            throw new NotSupportedException("Only bitmap-clamp EMF+ image attributes are supported.");
        }

        return new(0, default, IsAttributes: true);
    }

    /// <summary>Verifies that the drawing maps the whole bitmap onto the complete device frame.</summary>
    /// <param name="data">The checked DrawImage payload.</param>
    /// <param name="size">The bitmap size.</param>
    /// <param name="compressed">Whether the destination rectangle uses signed integer coordinates.</param>
    /// <param name="transform">The world-to-device mapping.</param>
    /// <exception cref="NotSupportedException">An image is cropped, transformed, or not drawn over the whole frame.</exception>
    private static void ValidateRectangles(ReadOnlySpan<byte> data, ImageSize size, bool compressed, Matrix3x2 transform)
    {
        var expected = new EmfPlusRectangle(0, 0, size.Width, size.Height);
        var source = EmfPlusRectangle.Read(data[EmfPlusRasterFormat.SourceRectangleOffset..], compressed: false);
        var destination = EmfPlusRectangle.Read(data[EmfPlusRasterFormat.DestinationRectangleOffset..], compressed);
        if (source != expected || destination != expected || transform != Matrix3x2.Identity)
        {
            throw new NotSupportedException("Only full-frame, untransformed EMF+ bitmap drawings are supported.");
        }
    }
}
