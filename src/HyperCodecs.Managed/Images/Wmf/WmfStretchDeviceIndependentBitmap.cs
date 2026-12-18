// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Images.Wmf;

/// <summary>Reads and writes packed, direct-colour META_STRETCHDIB transfers (MS-WMF 2.3.1.6).</summary>
internal static class WmfStretchDeviceIndependentBitmap
{
    /// <summary>The complete record function word.</summary>
    internal const ushort Function = 0x0F43;

    /// <summary>The record prefix and operands before the bitmap pixels.</summary>
    internal const int HeaderBytes = WmfRecords.RecordHeaderBytes + OperandBytes + BmpHeader.InformationLength;

    /// <summary>The SRCCOPY reverse-Polish raster operation.</summary>
    private const uint SourceCopy = 0x00CC0020;

    /// <summary>The offset of DIB_RGB_COLORS after the raster operation.</summary>
    private const int ColorUsageOffset = sizeof(uint);

    /// <summary>The offset of the source height and width.</summary>
    private const int SourceExtentOffset = ColorUsageOffset + sizeof(ushort);

    /// <summary>The offset of the source Y and X origin.</summary>
    private const int SourceOriginOffset = SourceExtentOffset + WmfParameters.PointBytes;

    /// <summary>The offset of the destination height and width.</summary>
    private const int DestinationExtentOffset = SourceOriginOffset + WmfParameters.PointBytes;

    /// <summary>The offset of the destination Y and X origin.</summary>
    private const int DestinationOriginOffset = DestinationExtentOffset + WmfParameters.PointBytes;

    /// <summary>The size of the operands before the device independent bitmap header.</summary>
    private const int OperandBytes = DestinationOriginOffset + WmfParameters.PointBytes;

    /// <summary>The offset of the signed height in a BITMAPINFOHEADER.</summary>
    private const int BitmapHeightOffset = sizeof(uint) + sizeof(int);

    /// <summary>The offset of the plane count in a BITMAPINFOHEADER.</summary>
    private const int BitmapPlanesOffset = BitmapHeightOffset + sizeof(int);

    /// <summary>The offset of the pixel bit count in a BITMAPINFOHEADER.</summary>
    private const int BitmapDepthOffset = BitmapPlanesOffset + sizeof(ushort);

    /// <summary>The offset of the number of explicitly supplied colours in a BITMAPINFOHEADER.</summary>
    private const int BitmapColorCountOffset = 32;

    /// <summary>Writes a full-image SRCCOPY transfer with a top-down 32-bit BI_RGB bitmap.</summary>
    /// <param name="destination">The prefix, record operands, and BITMAPINFOHEADER storage.</param>
    /// <param name="size">The signed 16-bit extents of the source and destination rectangle.</param>
    /// <param name="recordWords">The length of the entire transfer record, including the pixel payload.</param>
    internal static void WriteHeader(Span<byte> destination, ImageSize size, uint recordWords)
    {
        destination[..HeaderBytes].Clear();
        WmfRecords.WritePrefix(destination, recordWords, Function);
        var operands = destination[WmfRecords.RecordHeaderBytes..];
        BinaryPrimitives.WriteUInt32LittleEndian(operands, SourceCopy);
        WmfParameters.WriteExtent(operands[SourceExtentOffset..], size);
        WmfParameters.WriteExtent(operands[DestinationExtentOffset..], size);

        var bitmap = operands[OperandBytes..];
        BinaryPrimitives.WriteUInt32LittleEndian(bitmap, BmpHeader.InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap[sizeof(uint)..], size.Width);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap[BitmapHeightOffset..], -size.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap[BitmapPlanesOffset..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap[BitmapDepthOffset..], BmpHeader.DoubleWordDepth);
    }

    /// <summary>Reads the logical area a supported transfer targets.</summary>
    /// <param name="data">The transfer record operands after its prefix.</param>
    /// <returns>The destination rectangle in logical coordinates.</returns>
    /// <exception cref="InvalidDataException">The transfer is truncated or has an empty destination.</exception>
    /// <exception cref="NotSupportedException">The transfer uses a negative destination extent.</exception>
    internal static WmfBounds ReadDestination(ReadOnlySpan<byte> data)
    {
        if (data.Length < OperandBytes)
        {
            throw new InvalidDataException("The WMF bitmap transfer operands are truncated.");
        }

        var extent = WmfParameters.ReadReversedPoint(data.Slice(DestinationExtentOffset, WmfParameters.PointBytes));
        var origin = WmfParameters.ReadReversedPoint(data.Slice(DestinationOriginOffset, WmfParameters.PointBytes));
        if (extent.X == 0 || extent.Y == 0)
        {
            throw new InvalidDataException("The WMF bitmap transfer has an empty destination.");
        }

        if (extent.X < 0 || extent.Y < 0)
        {
            throw new NotSupportedException("The WMF bitmap transfer uses a negative destination extent.");
        }

        return new(origin.X, origin.Y, origin.X + extent.X, origin.Y + extent.Y);
    }

    /// <summary>Applies SRCCOPY to a packed 24- or 32-bit BI_RGB bitmap.</summary>
    /// <param name="canvas">The caller-owned raster and drawing budget.</param>
    /// <param name="context">The active mapping and clipping rectangle.</param>
    /// <param name="data">The transfer record operands after its prefix.</param>
    /// <param name="cancellationToken">Cancels header parsing and playback.</param>
    internal static void Draw(scoped ref WmfCanvas canvas, in WmfContext context, scoped ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        var destination = ReadDestination(data);
        var bitmap = data[OperandBytes..];
        var header = BmpHeader.Read(bitmap, cancellationToken);
        ValidateSource(data, bitmap, in header);

        WmfDeviceIndependentBitmapRaster.Draw(ref canvas, in context, destination, bitmap[header.HeaderLength..], in header);
    }

    /// <summary>Checks that the operation copies a complete uncompressed truecolour bitmap with no palette.</summary>
    /// <param name="operands">The transfer record operands.</param>
    /// <param name="bitmap">The embedded bitmap including its header.</param>
    /// <param name="header">The validated bitmap layout.</param>
    /// <exception cref="NotSupportedException">The source operation, cropping, or bitmap layout is not supported.</exception>
    private static void ValidateSource(ReadOnlySpan<byte> operands, ReadOnlySpan<byte> bitmap, in BmpHeader header)
    {
        var origin = WmfParameters.ReadReversedPoint(operands.Slice(SourceOriginOffset, WmfParameters.PointBytes));
        var extent = WmfParameters.ReadReversedPoint(operands.Slice(SourceExtentOffset, WmfParameters.PointBytes));
        if (BinaryPrimitives.ReadUInt32LittleEndian(operands) != SourceCopy
            || BinaryPrimitives.ReadUInt16LittleEndian(operands[ColorUsageOffset..]) != 0
            || origin != default
            || extent.X != header.Size.Width
            || extent.Y != header.Size.Height
            || !IsSupportedBitmap(bitmap, in header))
        {
            throw new NotSupportedException("Only whole uncompressed RGB bitmaps with SRCCOPY are supported in WMF bitmap transfers.");
        }
    }

    /// <summary>Identifies packed BGR and BGRX bitmaps without a colour table.</summary>
    /// <param name="bitmap">The embedded bitmap including its header.</param>
    /// <param name="header">The validated bitmap layout.</param>
    /// <returns>Whether this transfer can read the bitmap's layout.</returns>
    private static bool IsSupportedBitmap(ReadOnlySpan<byte> bitmap, in BmpHeader header) =>
        header.HeaderLength == BmpHeader.InformationLength
        && header.Compression == BmpCompression.RedGreenBlue
        && header.BitsPerPixel is BmpHeader.BlueGreenRedDepth or BmpHeader.DoubleWordDepth
        && BinaryPrimitives.ReadUInt32LittleEndian(bitmap[BitmapColorCountOffset..]) == 0;
}
