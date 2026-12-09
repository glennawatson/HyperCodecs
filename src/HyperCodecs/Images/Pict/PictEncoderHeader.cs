// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Pict;

/// <summary>Writes the extended version 2 picture header and its DirectBitsRect prefix.</summary>
internal static class PictEncoderHeader
{
    /// <summary>The maximum width that fits a PixMap's 14-bit rowBytes field.</summary>
    internal const int MaximumWidth = RowBytesMask / ImageSize.PixelBytes;

    /// <summary>The number of colour components written into the direct PixMap.</summary>
    internal const int ComponentCount = 3;

    /// <summary>The high-order rowBytes bit that distinguishes a PixMap from a BitMap.</summary>
    private const int PixelMapFlag = 0x8000;

    /// <summary>The low rowBytes bits available for the unpacked stride.</summary>
    private const int RowBytesMask = 0x3FFF;

    /// <summary>The required zero preamble for a standalone PICT file.</summary>
    private const int PreambleBytes = 512;

    /// <summary>The size of the picture header through its extended HeaderOp payload.</summary>
    private const int PictureHeaderBytes = 40;

    /// <summary>The size of a Clip record with a rectangular region, including the operation code.</summary>
    private const int ClipRecordBytes = 12;

    /// <summary>The size of DirectBitsRect's operation code and fixed operands.</summary>
    private const int BitmapHeaderBytes = 70;

    /// <summary>The version operation code and version marker.</summary>
    private const uint VersionTag = 0x001102FF;

    /// <summary>The HeaderOp operation code.</summary>
    private const ushort HeaderOperation = 0x0C00;

    /// <summary>The header version word for extended version 2.</summary>
    private const ushort ExtendedVersion = 0xFFFE;

    /// <summary>The stored resolution as a 16.16 fixed-point value indicating 72 dpi.</summary>
    private const uint Resolution = 0x00480000;

    /// <summary>The operation code that establishes the clip region.</summary>
    private const ushort ClipOperation = 0x0001;

    /// <summary>The size of a fully rectangular region, including its size word.</summary>
    private const ushort RectangleRegionBytes = ClipRecordBytes - sizeof(ushort);

    /// <summary>The DirectBitsRect operation code.</summary>
    private const ushort DirectBitsRectangle = 0x009A;

    /// <summary>The required PixMap base address placeholder.</summary>
    private const uint BaseAddress = 0x000000FF;

    /// <summary>The PixMap packType for separate PackBits-compressed colour components.</summary>
    private const ushort PackComponents = 4;

    /// <summary>The PixMap pixelType indicating direct colours.</summary>
    private const ushort DirectPixelType = 16;

    /// <summary>The logical width of a PixMap pixel including its unused high byte.</summary>
    private const ushort PixelBits = 32;

    /// <summary>The width of each colour component.</summary>
    private const ushort ComponentBits = 8;

    /// <summary>Writes the file prefix and all operands ahead of the first raster scan line.</summary>
    /// <param name="destination">The writer positioned at the start of the file.</param>
    /// <param name="size">The dimensions in both source and destination coordinates.</param>
    internal static void Write(IBufferWriter<byte> destination, ImageSize size)
    {
        // Inside Macintosh: Imaging With QuickDraw, Appendix A, pages A-14 to A-16.
        const int Length = PreambleBytes + PictureHeaderBytes + ClipRecordBytes + BitmapHeaderBytes;
        var file = destination.GetSpan(Length)[..Length];
        file.Clear();
        var fields = file[PreambleBytes..];
        WritePicture(ref fields, size);
        Word(ref fields, ClipOperation);
        Word(ref fields, RectangleRegionBytes);
        Rectangle(ref fields, size);
        WriteBitmap(ref fields, size);
        destination.Advance(Length);
    }

    /// <summary>Writes the version, frame and 72 dpi extended header.</summary>
    /// <param name="fields">The unwritten resource header bytes.</param>
    /// <param name="size">The dimensions of the picture frame.</param>
    private static void WritePicture(ref Span<byte> fields, ImageSize size)
    {
        // QuickDraw uses EndPic for version 2. The obsolete version 1 size word can remain zero.
        Word(ref fields, 0);
        Rectangle(ref fields, size);
        Long(ref fields, VersionTag);
        Word(ref fields, HeaderOperation);
        Word(ref fields, ExtendedVersion);
        Word(ref fields, 0);
        Long(ref fields, Resolution);
        Long(ref fields, Resolution);
        Rectangle(ref fields, size);
        Long(ref fields, 0);
    }

    /// <summary>Writes the direct-colour PixMap and its unscaled CopyBits operation.</summary>
    /// <param name="fields">The unwritten bitmap record.</param>
    /// <param name="size">The dimensions of all three rectangles.</param>
    private static void WriteBitmap(ref Span<byte> fields, ImageSize size)
    {
        Word(ref fields, DirectBitsRectangle);
        Long(ref fields, BaseAddress);
        Word(ref fields, (ushort)(PixelMapFlag | (size.Width * ImageSize.PixelBytes)));
        Rectangle(ref fields, size);
        Word(ref fields, 0);
        Word(ref fields, size.Width == 1 ? (ushort)1 : PackComponents);
        Long(ref fields, 0);
        Long(ref fields, Resolution);
        Long(ref fields, Resolution);
        Word(ref fields, DirectPixelType);
        Word(ref fields, PixelBits);
        Word(ref fields, ComponentCount);
        Word(ref fields, ComponentBits);
        Long(ref fields, 0);
        Long(ref fields, 0);
        Long(ref fields, 0);
        Rectangle(ref fields, size);
        Rectangle(ref fields, size);
        Word(ref fields, 0);
    }

    /// <summary>Stores a rectangle with its origin at zero.</summary>
    /// <param name="fields">The unwritten header bytes.</param>
    /// <param name="size">The positive extent of the rectangle.</param>
    private static void Rectangle(ref Span<byte> fields, ImageSize size)
    {
        Word(ref fields, 0);
        Word(ref fields, 0);
        Word(ref fields, (ushort)size.Height);
        Word(ref fields, (ushort)size.Width);
    }

    /// <summary>Appends one QuickDraw word.</summary>
    /// <param name="fields">The unwritten header bytes.</param>
    /// <param name="value">The word value.</param>
    private static void Word(ref Span<byte> fields, ushort value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(fields, value);
        fields = fields[sizeof(ushort)..];
    }

    /// <summary>Appends one QuickDraw long.</summary>
    /// <param name="fields">The unwritten header bytes.</param>
    /// <param name="value">The long value.</param>
    private static void Long(ref Span<byte> fields, uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(fields, value);
        fields = fields[sizeof(uint)..];
    }
}
