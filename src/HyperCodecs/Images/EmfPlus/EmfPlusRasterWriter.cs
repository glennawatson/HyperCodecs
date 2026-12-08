// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Emf;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Writes the MS-EMFPLUS records for an uncompressed raster drawing.</summary>
internal static class EmfPlusRasterWriter
{
    /// <summary>The size of the three EMR_COMMENT records, excluding pixel data.</summary>
    internal const int CommentOverhead = SettingsCommentBytes + BitmapCommentPrefixBytes + DrawingCommentBytes;

    /// <summary>The record type for an EMF comment.</summary>
    private const uint EnhancedMetafileRecordComment = 70;

    /// <summary>The comment data identifier selecting embedded EMF+ records.</summary>
    private const uint EmfPlusIdentifier = 0x2B464D45;

    /// <summary>The first EMF+ record type.</summary>
    private const ushort Start = 0x4001;

    /// <summary>The last EMF+ record type.</summary>
    private const ushort End = 0x4002;

    /// <summary>The record type declaring a drawing object.</summary>
    private const ushort Object = 0x4008;

    /// <summary>The page scale and unit record type.</summary>
    private const ushort SetPage = 0x4030;

    /// <summary>The graphics header flag for a display reference device.</summary>
    private const uint DisplayDevice = 1;

    /// <summary>The object table slot assigned to the only bitmap in the file.</summary>
    private const ushort ImageIdentifier = 0;

    /// <summary>The object table slot assigned to the bitmap's edge handling attributes.</summary>
    private const ushort AttributesIdentifier = 1;

    /// <summary>The outer comment's fixed bytes including its EMF+ identifier.</summary>
    private const int CommentHeaderBytes = sizeof(uint) + sizeof(uint) + sizeof(uint) + sizeof(uint);

    /// <summary>The serialized EMF+ header data bytes before the next EMF+ record.</summary>
    private const int HeaderDataBytes = sizeof(uint) + sizeof(uint) + sizeof(uint) + sizeof(uint);

    /// <summary>The EMF+ header followed by four drawing settings.</summary>
    private const int SettingsRecords = 5;

    /// <summary>The attributes object, the image drawing record, and the EMF+ end marker.</summary>
    private const int DrawingRecords = 3;

    /// <summary>The outer comment holding the EMF+ header and the raster settings.</summary>
    private const int SettingsCommentBytes = CommentHeaderBytes + (SettingsRecords * EmfPlusRasterFormat.RecordHeaderBytes)
        + HeaderDataBytes + sizeof(float);

    /// <summary>The outer comment header and bitmap object metadata before the first pixel.</summary>
    private const int BitmapCommentPrefixBytes = CommentHeaderBytes + EmfPlusRasterFormat.RecordHeaderBytes + EmfPlusRasterFormat.BitmapHeaderBytes;

    /// <summary>The data bytes of a DrawImage record using a floating-point rectangle.</summary>
    private const int DrawingDataBytes = EmfPlusRasterFormat.DestinationRectangleOffset + EmfPlusRectangle.FloatBytes;

    /// <summary>The outer comment holding the image attributes, DrawImage and EMF+ EOF.</summary>
    private const int DrawingCommentBytes = CommentHeaderBytes + (DrawingRecords * EmfPlusRasterFormat.RecordHeaderBytes)
        + EmfPlusRasterFormat.AttributesBytes + DrawingDataBytes;

    /// <summary>Starts the EMF+ layer and selects pixel units, nearest-neighbor sampling and source-copy blending.</summary>
    /// <param name="destination">The output positioned immediately after EMR_HEADER.</param>
    internal static void WriteSettings(IBufferWriter<byte> destination)
    {
        var comment = destination.GetSpan(SettingsCommentBytes)[..SettingsCommentBytes];
        comment.Clear();
        var records = WriteCommentHeader(comment, SettingsCommentBytes);
        var data = WriteRecordHeader(ref records, Start, 0, HeaderDataBytes);
        WriteGraphicsHeader(data);

        data = WriteRecordHeader(ref records, SetPage, EmfPlusRasterFormat.PixelUnit, sizeof(float));
        BinaryPrimitives.WriteSingleLittleEndian(data, 1);
        _ = WriteRecordHeader(ref records, EmfPlusRasterFormat.SetInterpolation, EmfPlusRasterFormat.NearestNeighbor, 0);
        _ = WriteRecordHeader(ref records, EmfPlusRasterFormat.SetPixelOffset, EmfPlusRasterFormat.HalfPixel, 0);
        _ = WriteRecordHeader(ref records, EmfPlusRasterFormat.SetCompositing, EmfPlusRasterFormat.SourceCopy, 0);
        destination.Advance(SettingsCommentBytes);
    }

    /// <summary>Declares a top-down bitmap object, whose pixel bytes follow immediately.</summary>
    /// <param name="destination">The output writer.</param>
    /// <param name="size">The validated bitmap dimensions.</param>
    /// <param name="pixelBytes">The exact uncompressed pixel data length.</param>
    internal static void WriteBitmapHeader(IBufferWriter<byte> destination, ImageSize size, int pixelBytes)
    {
        var comment = destination.GetSpan(BitmapCommentPrefixBytes)[..BitmapCommentPrefixBytes];
        var record = WriteCommentHeader(comment, BitmapCommentPrefixBytes + pixelBytes);
        WriteRecordPrefix(record, Object, EmfPlusRasterFormat.ImageObject, EmfPlusRasterFormat.BitmapHeaderBytes + pixelBytes);
        var data = record[EmfPlusRasterFormat.RecordHeaderBytes..];
        BinaryPrimitives.WriteUInt32LittleEndian(data, EmfPlusRasterFormat.GraphicsVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(data[sizeof(uint)..], EmfPlusRasterFormat.Bitmap);
        BinaryPrimitives.WriteInt32LittleEndian(data[EmfPlusRasterFormat.WidthOffset..], size.Width);
        BinaryPrimitives.WriteInt32LittleEndian(data[EmfPlusRasterFormat.HeightOffset..], size.Height);
        BinaryPrimitives.WriteInt32LittleEndian(data[EmfPlusRasterFormat.StrideOffset..], size.Width * ImageSize.PixelBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(data[EmfPlusRasterFormat.PixelFormatOffset..], EmfPlusRasterFormat.AlphaRedGreenBlue32);
        BinaryPrimitives.WriteUInt32LittleEndian(data[EmfPlusRasterFormat.BitmapDataTypeOffset..], EmfPlusRasterFormat.RawPixels);
        destination.Advance(BitmapCommentPrefixBytes);
    }

    /// <summary>Draws the bitmap over the full frame and closes the EMF+ layer.</summary>
    /// <param name="destination">The output positioned after the last bitmap pixel.</param>
    /// <param name="size">The dimensions of the bitmap in pixel units.</param>
    internal static void WriteDrawing(IBufferWriter<byte> destination, ImageSize size)
    {
        var comment = destination.GetSpan(DrawingCommentBytes)[..DrawingCommentBytes];
        comment.Clear();
        var records = WriteCommentHeader(comment, DrawingCommentBytes);
        var attributes = WriteRecordHeader(ref records, Object, EmfPlusRasterFormat.AttributesObject | AttributesIdentifier, EmfPlusRasterFormat.AttributesBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(attributes, EmfPlusRasterFormat.GraphicsVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(attributes[EmfPlusRasterFormat.WrapModeOffset..], EmfPlusRasterFormat.WrapClamp);
        BinaryPrimitives.WriteUInt32LittleEndian(attributes[EmfPlusRasterFormat.ClampOptionOffset..], EmfPlusRasterFormat.BitmapClamp);

        var drawing = WriteRecordHeader(ref records, EmfPlusRasterFormat.DrawImage, ImageIdentifier, DrawingDataBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(drawing, AttributesIdentifier);
        BinaryPrimitives.WriteUInt32LittleEndian(drawing[sizeof(uint)..], EmfPlusRasterFormat.PixelUnit);
        WriteRectangleSize(drawing[EmfPlusRasterFormat.SourceRectangleOffset..], size);
        WriteRectangleSize(drawing[EmfPlusRasterFormat.DestinationRectangleOffset..], size);
        _ = WriteRecordHeader(ref records, End, 0, 0);
        destination.Advance(DrawingCommentBytes);
    }

    /// <summary>Writes the EMR_COMMENT header and bounds the start of the embedded records.</summary>
    /// <param name="output">The comment bytes available in the current writer block.</param>
    /// <param name="size">The total comment size, including later pixel writes.</param>
    /// <returns>The bytes available after the comment identifier.</returns>
    private static Span<byte> WriteCommentHeader(Span<byte> output, int size)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(output, EnhancedMetafileRecordComment);
        BinaryPrimitives.WriteInt32LittleEndian(output[sizeof(uint)..], size);
        BinaryPrimitives.WriteInt32LittleEndian(output[(sizeof(uint) + sizeof(uint))..], size - CommentHeaderBytes + sizeof(uint));
        BinaryPrimitives.WriteUInt32LittleEndian(output[(CommentHeaderBytes - sizeof(uint))..], EmfPlusIdentifier);
        return output[CommentHeaderBytes..];
    }

    /// <summary>Writes the EMF+ header fields using the reference display resolution.</summary>
    /// <param name="data">The fixed header payload.</param>
    private static void WriteGraphicsHeader(Span<byte> data)
    {
        const int dotsPerInchOffset = sizeof(uint) + sizeof(uint);
        BinaryPrimitives.WriteUInt32LittleEndian(data, EmfPlusRasterFormat.GraphicsVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(data[sizeof(uint)..], DisplayDevice);
        BinaryPrimitives.WriteUInt32LittleEndian(data[dotsPerInchOffset..], EmfContainerWriter.ReferenceDotsPerInch);
        BinaryPrimitives.WriteUInt32LittleEndian(data[(dotsPerInchOffset + sizeof(uint))..], EmfContainerWriter.ReferenceDotsPerInch);
    }

    /// <summary>Writes one record prefix, advances past it and its data, and exposes its payload.</summary>
    /// <param name="remaining">The available bytes in the current comment.</param>
    /// <param name="type">The EMF+ record type.</param>
    /// <param name="flags">The flags defined by the record type.</param>
    /// <param name="dataBytes">The payload byte count excluding the record prefix.</param>
    /// <returns>The record payload span.</returns>
    private static Span<byte> WriteRecordHeader(ref Span<byte> remaining, ushort type, ushort flags, int dataBytes)
    {
        WriteRecordPrefix(remaining, type, flags, dataBytes);
        var data = remaining.Slice(EmfPlusRasterFormat.RecordHeaderBytes, dataBytes);
        remaining = remaining[(EmfPlusRasterFormat.RecordHeaderBytes + dataBytes)..];
        return data;
    }

    /// <summary>Writes the fixed record prefix without assuming the payload fits in this writer block.</summary>
    /// <param name="record">The output at the record start.</param>
    /// <param name="type">The EMF+ record type.</param>
    /// <param name="flags">The flags defined by the record type.</param>
    /// <param name="dataBytes">The declared payload byte count.</param>
    private static void WriteRecordPrefix(Span<byte> record, ushort type, ushort flags, int dataBytes)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(record, type);
        BinaryPrimitives.WriteUInt16LittleEndian(record[sizeof(ushort)..], flags);
        BinaryPrimitives.WriteInt32LittleEndian(record[sizeof(uint)..], EmfPlusRasterFormat.RecordHeaderBytes + dataBytes);
        BinaryPrimitives.WriteInt32LittleEndian(record[(sizeof(uint) + sizeof(uint))..], dataBytes);
    }

    /// <summary>Writes the width and height of an origin-zero rectangle.</summary>
    /// <param name="data">The cleared EmfPlusRectF payload.</param>
    /// <param name="size">The validated exact floating-point dimensions.</param>
    private static void WriteRectangleSize(Span<byte> data, ImageSize size)
    {
        const int widthOffset = sizeof(float) + sizeof(float);
        BinaryPrimitives.WriteSingleLittleEndian(data[widthOffset..], size.Width);
        BinaryPrimitives.WriteSingleLittleEndian(data[(widthOffset + sizeof(float))..], size.Height);
    }
}
