// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.TestData;

/// <summary>An original EMF sample written from the record layouts in MS-EMF.</summary>
internal static class EmfFixture
{
    /// <summary>The low byte of each encoded RGB pixel.</summary>
    internal const byte DeviceIndependentBitmapBlue = 0x1D;

    /// <summary>The rightmost device coordinate minus the origin plus one.</summary>
    private const int Width = 256;

    /// <summary>The bottom device coordinate minus the origin plus one.</summary>
    private const int Height = 192;

    /// <summary>The unsigned bit pattern for the device's left coordinate.</summary>
    private const uint NegativeOrigin = 0xFFFFFFF4;

    /// <summary>The offset of the EMF byte count.</summary>
    private const int BytesField = 48;

    /// <summary>Gets the encoded width and height in pixels.</summary>
    internal static ImageSize Size => new(Width, Height);

    /// <summary>Creates a file with a clipped transformed rectangle, compact polygon, line, and pixel.</summary>
    /// <returns>The encoded fixture.</returns>
    internal static byte[] Create()
    {
        ReadOnlySpan<uint> fields =
        [

            // Header: device bounds (-12, 20) through (243, 211).
            0x01, 0x58, NegativeOrigin, 0x14, 0xF3, 0xD3, 0, 0, 0x1A75, 0x13D8, 0x464D4520, 0x10000, 0, 0x13, 0x03,
            0, 0, 0, 0x3C0, 0x2D0, 0xFE, 0xBF,

            0x0C, 0x10, NegativeOrigin, 0x14, // SetViewportOrgEx: device origin.
            0x27, 0x18, 1, 0, 0x00A74219, 0, // CreateBrushIndirect: blue.
            0x25, 0x0C, 0x80000008, // SelectObject: null pen.
            0x25, 0x0C, 1, // SelectObject: blue brush.
            0x2B, 0x18, 0x14, 0x0A, 0x78, 0x50, // Rectangle: [20, 120) by [10, 80).

            0x21, 0x08, // SaveDC.
            0x23, 0x20, 0x3F800000, 0, 0, 0x3F800000, 0x41000000, 0x41800000, // SetWorldTransform: translate (+8, +16).
            0x1E, 0x18, 0x18, 0x14, 0x50, 0x2B, // IntersectClipRect: [32, 88) by [36, 59) after translation.
            0x27, 0x18, 0x02, 0, 0x006CCC51, 0, // CreateBrushIndirect: green.
            0x25, 0x0C, 0x02, // SelectObject: green brush.
            0x2B, 0x18, 0, 0, 0x64, 0x64, // Rectangle: fills the clip.
            0x22, 0x0C, uint.MaxValue, // RestoreDC: blue brush and original transform.

            0x56, 0x28, 0x96, 0x78, 0xAA, 0x8C, 0x03, 0x00780096, 0x007800AA, 0x008C0096, // Polygon16.
            0x25, 0x0C, 0x80000007, // SelectObject: black pen.
            0x1B, 0x10, 0, 0x64, // MoveToEx: (0, 100).
            0x36, 0x10, 0xB5, 0x64, // LineTo: (181, 100), final pixel excluded.
            0x0F, 0x14, 0xC8, 0x96, 0x001D41D3, // SetPixelV: (200, 150), red.
            0x0E, 0x14, 0, 0x10, 0x14, // EOF: no palette.
        ];

        var source = new byte[fields.Length * sizeof(uint)];
        WriteWords(fields, source);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(BytesField), source.Length);
        return source;
    }

    /// <summary>Encodes a BGRX bitmap in a single SRCCOPY StretchDIBits record.</summary>
    /// <param name="size">The bitmap and output dimensions.</param>
    /// <param name="topDown">Whether the bitmap's first encoded row is its top row.</param>
    /// <returns>The complete enhanced metafile.</returns>
    internal static byte[] CreateDeviceIndependentBitmap(ImageSize size, bool topDown)
    {
        const int PixelOffset = 208;
        const int BitmapFieldsLength = 120;
        const int EndLength = 20;
        var (width, height) = size;
        var w = checked((uint)width);
        var h = checked((uint)height);
        var bitmapLength = size.RedGreenBlueAlphaByteCount;
        var source = new byte[PixelOffset + bitmapLength + EndLength];
        var signedHeight = topDown ? unchecked((uint)-height) : h;
        ReadOnlySpan<uint> fields =
        [
            0x01, 0x58, 0, 0, w - 1, h - 1, 0, 0, w, h, 0x464D4520, 0x10000, (uint)source.Length, 0x03, 1,
            0, 0, 0, 0x3C0, 0x2D0, 0xFE, 0xBF,
            0x51, (uint)(BitmapFieldsLength + bitmapLength), 0, 0, w - 1, h - 1,
            0, 0, 0, 0, w, h, 0x50, 0x28, BitmapFieldsLength, (uint)bitmapLength, 0, 0x00CC0020, w, h,
            0x28, w, signedHeight, 0x00200001, 0, (uint)bitmapLength, 0, 0, 0, 0,
        ];
        ReadOnlySpan<uint> end = [0x0E, EndLength, 0, 0x10, EndLength];
        WriteWords(fields, source);
        FillDeviceIndependentBitmap(source.AsSpan(PixelOffset, bitmapLength), size, topDown);
        WriteWords(end, source.AsSpan(PixelOffset + bitmapLength));
        return source;
    }

    /// <summary>Writes a deterministic horizontal red ramp and vertical green ramp in BGRX byte order.</summary>
    /// <param name="bits">The packed bitmap rows.</param>
    /// <param name="size">The bitmap dimensions.</param>
    /// <param name="topDown">Whether scanlines are stored from the top of the bitmap.</param>
    private static void FillDeviceIndependentBitmap(Span<byte> bits, ImageSize size, bool topDown)
    {
        const int Red = 2;
        const int Reserved = 3;
        const int PixelBytes = 4;
        const byte ReservedValue = 0xAB;
        for (var row = 0; row < size.Height; row++)
        {
            var y = topDown ? row : size.Height - row - 1;
            for (var x = 0; x < size.Width; x++)
            {
                var offset = ((row * size.Width) + x) * PixelBytes;
                bits[offset] = DeviceIndependentBitmapBlue;
                bits[offset + 1] = unchecked((byte)y);
                bits[offset + Red] = unchecked((byte)x);
                bits[offset + Reserved] = ReservedValue;
            }
        }
    }

    /// <summary>Writes DWORD fields in file byte order independently of the test host.</summary>
    /// <param name="fields">The wire field values.</param>
    /// <param name="destination">The field bytes.</param>
    private static void WriteWords(ReadOnlySpan<uint> fields, Span<byte> destination)
    {
        for (var index = 0; index < fields.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination[(index * sizeof(uint))..], fields[index]);
        }
    }
}
