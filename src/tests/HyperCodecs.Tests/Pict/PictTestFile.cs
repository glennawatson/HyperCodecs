// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Pict;

namespace HyperCodecs.Tests.Pict;

/// <summary>Builds QuickDraw pictures from the Apple operation code layouts and plays them back.</summary>
internal static class PictTestFile
{
    /// <summary>The opaque white that fills a new canvas.</summary>
    internal const uint WhitePixel = 0xFFFFFFFF;

    /// <summary>The opaque black foreground default.</summary>
    internal const uint BlackPixel = 0xFF000000;

    /// <summary>The opaque pixel of QuickDraw red.</summary>
    internal const uint RedPixel = 0xFF0000FF;

    /// <summary>The opaque pixel of QuickDraw green.</summary>
    internal const uint GreenPixel = 0xFF00FF00;

    /// <summary>The opaque pixel of QuickDraw blue.</summary>
    internal const uint BluePixel = 0xFFFF0000;

    /// <summary>The Clip operation code.</summary>
    internal const int ClipCode = 0x01;

    /// <summary>The BackgroundPattern operation code.</summary>
    internal const int BackgroundPatternCode = 0x02;

    /// <summary>The PenSize operation code.</summary>
    internal const int PenSizeCode = 0x07;

    /// <summary>The PenMode operation code.</summary>
    internal const int PenModeCode = 0x08;

    /// <summary>The PenPattern operation code.</summary>
    internal const int PenPatternCode = 0x09;

    /// <summary>The FillPattern operation code.</summary>
    internal const int FillPatternCode = 0x0A;

    /// <summary>The OvalSize operation code.</summary>
    internal const int OvalSizeCode = 0x0B;

    /// <summary>The original foreground color operation code.</summary>
    internal const int ForegroundCode = 0x0E;

    /// <summary>The original background color operation code.</summary>
    internal const int BackgroundCode = 0x0F;

    /// <summary>The RGB foreground color operation code.</summary>
    internal const int RedGreenBlueForegroundCode = 0x1A;

    /// <summary>The RGB background color operation code.</summary>
    internal const int RedGreenBlueBackgroundCode = 0x1B;

    /// <summary>The frame verb of the rectangle family.</summary>
    internal const int FrameRectangle = 0x30;

    /// <summary>The paint verb of the rectangle family.</summary>
    internal const int PaintRectangle = 0x31;

    /// <summary>The erase verb of the rectangle family.</summary>
    internal const int EraseRectangle = 0x32;

    /// <summary>The invert verb of the rectangle family.</summary>
    internal const int InvertRectangle = 0x33;

    /// <summary>The fill verb of the rectangle family.</summary>
    internal const int FillRectangle = 0x34;

    /// <summary>The offset from a verb to its same-bounds form.</summary>
    internal const int SameBounds = 0x08;

    /// <summary>The offset from the rectangle family to the rounded rectangle family.</summary>
    internal const int RoundFamilyOffset = 0x10;

    /// <summary>The offset from the rectangle family to the oval family.</summary>
    internal const int OvalFamilyOffset = 0x20;

    /// <summary>The offset from the rectangle family to the region family.</summary>
    internal const int RegionFamilyOffset = 0x50;

    /// <summary>The number of bytes in the version 2 header after the header operation code.</summary>
    private const int VersionTwoHeaderBytes = 24;

    /// <summary>The size of a region that holds only its bounds.</summary>
    private const int RectangleRegionBytes = 10;

    /// <summary>Encodes 16-bit big-endian words.</summary>
    /// <param name="values">The words, truncated to 16 bits.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Words(params int[] values)
    {
        var bytes = new byte[values.Length * sizeof(ushort)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(index * sizeof(ushort)), (ushort)values[index]);
        }

        return bytes;
    }

    /// <summary>Encodes an eight-byte pattern.</summary>
    /// <param name="pattern">The pattern, top-left bit first.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Pattern(ulong pattern)
    {
        var bytes = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, pattern);
        return bytes;
    }

    /// <summary>Encodes a 32-bit big-endian value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Long(uint value)
    {
        var bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    /// <summary>Encodes a rectangle region that holds only its bounds.</summary>
    /// <param name="bounds">The top, left, bottom and right edges.</param>
    /// <returns>The region bytes.</returns>
    internal static byte[] Region(params int[] bounds) => [.. Words(RectangleRegionBytes), .. Words(bounds)];

    /// <summary>Builds a version 2 operation with an even-length payload.</summary>
    /// <param name="code">The word-sized operation code.</param>
    /// <param name="payload">The payload, padded to a whole word when it is odd.</param>
    /// <returns>The operation.</returns>
    internal static byte[] Operation(int code, params byte[] payload) =>
        [.. Words(code), .. payload, .. (payload.Length % sizeof(ushort) == 0 ? Array.Empty<byte>() : new byte[1])];

    /// <summary>Builds a version 1 operation.</summary>
    /// <param name="code">The byte-sized operation code.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The operation.</returns>
    internal static byte[] OperationOne(int code, params byte[] payload) => [(byte)code, .. payload];

    /// <summary>Builds a version 2 shape operation.</summary>
    /// <param name="code">The shape operation code.</param>
    /// <param name="bounds">The top, left, bottom and right edges, or nothing for a same-bounds form.</param>
    /// <returns>The operation.</returns>
    internal static byte[] Shape(int code, params int[] bounds) => Operation(code, Words(bounds));

    /// <summary>Builds a color operation from eight-bit channels.</summary>
    /// <param name="code">The foreground or background RGB operation code.</param>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The operation.</returns>
    internal static byte[] Color(int code, int red, int green, int blue) => Operation(code, Words(red << 0x08, green << 0x08, blue << 0x08));

    /// <summary>Builds a clip operation.</summary>
    /// <param name="bounds">The top, left, bottom and right edges.</param>
    /// <returns>The operation.</returns>
    internal static byte[] Clip(params int[] bounds) => Operation(ClipCode, Region(bounds));

    /// <summary>Builds a pen size operation.</summary>
    /// <param name="vertical">The pen height.</param>
    /// <param name="horizontal">The pen width.</param>
    /// <returns>The operation.</returns>
    internal static byte[] PenSize(int vertical, int horizontal) => Operation(PenSizeCode, Words(vertical, horizontal));

    /// <summary>Builds a version 2 picture.</summary>
    /// <param name="frame">The top, left, bottom and right edges of the frame.</param>
    /// <param name="operations">The operations before the end operation.</param>
    /// <returns>The picture resource.</returns>
    internal static byte[] Picture(int[] frame, params byte[][] operations) =>
        [
            .. Words(0),
            .. Words(frame),
            .. Words(0x0011, 0x02FF, 0x0C00),
            .. new byte[VersionTwoHeaderBytes],
            .. operations.SelectMany(static operation => operation),
            .. Words(0x00FF),
        ];

    /// <summary>Builds a version 1 picture.</summary>
    /// <param name="frame">The top, left, bottom and right edges of the frame.</param>
    /// <param name="operations">The operations before the end operation.</param>
    /// <returns>The picture resource.</returns>
    internal static byte[] PictureOne(int[] frame, params byte[][] operations) =>
        [
            .. Words(0),
            .. Words(frame),
            .. Words(0x1101),
            .. operations.SelectMany(static operation => operation),
            0xFF,
        ];

    /// <summary>Builds a rectangle that spans a whole square frame.</summary>
    /// <param name="side">The side length.</param>
    /// <returns>The top, left, bottom and right edges.</returns>
    internal static int[] Square(int side) => [0, 0, side, side];

    /// <summary>Renders a picture at its natural size.</summary>
    /// <param name="picture">The picture resource.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The RGBA bytes.</returns>
    internal static byte[] Render(byte[] picture, CancellationToken cancellationToken)
    {
        var size = PictImage.GetSize(picture, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        _ = PictImage.Decode(picture, pixels, cancellationToken);
        return pixels;
    }

    /// <summary>Reads one pixel from a rendered picture.</summary>
    /// <param name="pixels">The RGBA bytes.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The pixel with red in the lowest byte.</returns>
    internal static uint At(byte[] pixels, int width, int x, int y) => BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(((y * width) + x) * ImageSize.PixelBytes));

    /// <summary>Counts the pixels that differ from white.</summary>
    /// <param name="pixels">The RGBA bytes.</param>
    /// <returns>The number of changed pixels.</returns>
    internal static int Changed(byte[] pixels)
    {
        var count = 0;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(offset)) != WhitePixel)
            {
                count++;
            }
        }

        return count;
    }
}
