// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes a Windows bitmap file header, information header, and optional palette or channel masks.</summary>
internal static class BmpOutputHeader
{
    /// <summary>The file offset of the pixel array field.</summary>
    private const int FileOffsetField = 10;

    /// <summary>The information header's height field.</summary>
    private const int HeightField = 8;

    /// <summary>The information header's plane count field.</summary>
    private const int PlanesField = 12;

    /// <summary>The information header's bit depth field.</summary>
    private const int DepthField = 14;

    /// <summary>The information header's compression field.</summary>
    private const int CompressionField = 16;

    /// <summary>The information header's pixel array length field.</summary>
    private const int ImageLengthField = 20;

    /// <summary>The information header's palette size field.</summary>
    private const int ColoursUsedField = 32;

    /// <summary>The V4 colour space field.</summary>
    private const int ColourSpaceField = 56;

    /// <summary>The Windows LCS_sRGB identifier.</summary>
    private const uint Srgb = 0x73524742;

    /// <summary>Appends a BITMAPINFOHEADER and its optional tables.</summary>
    /// <param name="destination">The writer positioned at the start of the file.</param>
    /// <param name="header">The bitmap layout.</param>
    /// <param name="imageLength">The stored pixel array length.</param>
    /// <param name="palette">The RGB8 palette, or an empty span.</param>
    /// <param name="masks">The channel masks following the header, or an empty span.</param>
    internal static void Write(IBufferWriter<byte> destination, BmpHeader header, uint imageLength, ReadOnlySpan<byte> palette, ReadOnlySpan<uint> masks)
    {
        var colours = palette.Length / BmpBlueGreenRedRows.BlueGreenRedBytes;
        var maskOffset = BmpFileHeader.Length + BmpHeader.InformationLength;
        var paletteOffset = Math.Max(BmpFileHeader.Length + header.HeaderLength, maskOffset + (masks.Length * sizeof(uint)));
        var pixelOffset = paletteOffset + (colours * sizeof(uint));
        var output = destination.GetSpan(pixelOffset)[..pixelOffset];
        output.Clear();
        WriteFile(output, pixelOffset, imageLength);
        WriteInformation(output[BmpFileHeader.Length..], header, imageLength, colours);

        WriteMasks(output[maskOffset..], masks);
        WritePalette(palette, output[paletteOffset..]);
        destination.Advance(pixelOffset);
    }

    /// <summary>Writes the signature and absolute pixel offset into a cleared file header.</summary>
    /// <param name="output">The cleared bitmap file header.</param>
    /// <param name="pixelOffset">The offset from the file start.</param>
    /// <param name="imageLength">The stored pixel array length.</param>
    private static void WriteFile(Span<byte> output, int pixelOffset, uint imageLength)
    {
        "BM"u8.CopyTo(output);
        BinaryPrimitives.WriteUInt32LittleEndian(output[sizeof(ushort)..], imageLength + (uint)pixelOffset);
        BinaryPrimitives.WriteInt32LittleEndian(output[FileOffsetField..], pixelOffset);
    }

    /// <summary>Writes the fields shared by Windows information headers.</summary>
    /// <param name="output">The cleared information header.</param>
    /// <param name="header">The bitmap layout.</param>
    /// <param name="imageLength">The stored pixel array length.</param>
    /// <param name="colours">The number of RGBQUAD palette entries.</param>
    private static void WriteInformation(Span<byte> output, BmpHeader header, uint imageLength, int colours)
    {
        BinaryPrimitives.WriteInt32LittleEndian(output, header.HeaderLength);
        BinaryPrimitives.WriteInt32LittleEndian(output[sizeof(uint)..], header.Size.Width);
        BinaryPrimitives.WriteInt32LittleEndian(output[HeightField..], header.TopDown ? -header.Size.Height : header.Size.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(output[PlanesField..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(output[DepthField..], (ushort)header.BitsPerPixel);
        BinaryPrimitives.WriteUInt32LittleEndian(output[CompressionField..], (uint)header.Compression);
        BinaryPrimitives.WriteUInt32LittleEndian(output[ImageLengthField..], imageLength);
        BinaryPrimitives.WriteInt32LittleEndian(output[ColoursUsedField..], colours);
        if (header.HeaderLength >= BmpHeader.V4Length)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output[ColourSpaceField..], Srgb);
        }
    }

    /// <summary>Writes consecutive little-endian channel masks.</summary>
    /// <param name="output">The storage for the masks.</param>
    /// <param name="masks">The source masks in red, green, blue, alpha order.</param>
    private static void WriteMasks(Span<byte> output, ReadOnlySpan<uint> masks)
    {
        foreach (var mask in masks)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output, mask);
            output = output[sizeof(uint)..];
        }
    }

    /// <summary>Writes RGB triples as BGR0 palette entries.</summary>
    /// <param name="source">The packed RGB palette.</param>
    /// <param name="destination">The cleared palette storage.</param>
    private static void WritePalette(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        for (var offset = 0; offset < destination.Length; offset += sizeof(uint))
        {
            destination[offset] = source[BmpPalette.RedByte];
            destination[offset + 1] = source[1];
            destination[offset + BmpPalette.RedByte] = source[0];
            source = source[BmpBlueGreenRedRows.BlueGreenRedBytes..];
        }
    }
}
