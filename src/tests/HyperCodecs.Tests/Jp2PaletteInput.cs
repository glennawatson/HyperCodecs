// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds original JP2 palette metadata around an existing fixture codestream.</summary>
internal static class Jp2PaletteInput
{
    /// <summary>The first SIZ component precision byte in a raw codestream.</summary>
    internal const int FirstPrecision = 42;

    /// <summary>The three packed palette colour columns.</summary>
    internal const int ColorColumns = Jpeg2000Header.ColorComponents;

    /// <summary>The number of colors in the byte-indexed palette.</summary>
    private const int ByteEntries = byte.MaxValue + 1;

    /// <summary>The size of the fixed JP2 image header payload.</summary>
    private const int ImageHeaderBytes = 14;

    /// <summary>Gets the standard mapping of one index component to three palette columns.</summary>
    internal static ReadOnlySpan<byte> IndexedRedGreenBlue => [0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 1, 0x02];

    /// <summary>Gets CDEF entries for RGB followed by straight opacity.</summary>
    internal static ReadOnlySpan<byte> StraightRedGreenBlueAlpha => [0x00, 0x04, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 0x02, 0, 0x02, 0, 0, 0, 0x03, 0, 0x03, 0, 1, 0, 0];

    /// <summary>Wraps a single-component codestream in a three-channel, eight-bit palette.</summary>
    /// <param name="source">The raw index codestream.</param>
    /// <returns>The JP2 image with a generated palette.</returns>
    internal static byte[] BuildRedGreenBlue(ReadOnlySpan<byte> source) => Wrap(source, true, BuildBytePalette(ByteEntries), IndexedRedGreenBlue, []);

    /// <summary>Wraps a codestream so one RGB channel is direct and two use the palette.</summary>
    /// <param name="source">The raw single-component codestream.</param>
    /// <returns>The JP2 container with a mixed component mapping.</returns>
    internal static byte[] BuildMixedRedGreenBlue(ReadOnlySpan<byte> source) =>
        Wrap(source, true, BuildBytePalette(ByteEntries), [0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0x02], []);

    /// <summary>Builds an RGB palette whose channels depend differently on the entry index.</summary>
    /// <param name="count">The number of rows to write.</param>
    /// <returns>The PCLR payload.</returns>
    internal static byte[] BuildBytePalette(int count)
    {
        const int Header = Jp2PaletteBoxes.HeaderBytes + ColorColumns;
        var entries = new byte[Header + (ColorColumns * count)];
        BinaryPrimitives.WriteUInt16BigEndian(entries, (ushort)count);
        entries[sizeof(ushort)] = ColorColumns;
        entries.AsSpan(Jp2PaletteBoxes.HeaderBytes, ColorColumns).Fill(Jpeg2000SamplePrecision.ByteBits - 1);
        for (var index = 0; index < count; index++)
        {
            var entry = entries.AsSpan(Header + (index * ColorColumns), ColorColumns);
            var red = (byte)index;
            var green = (byte)(index >> Jpeg2000SamplePrecision.ByteBits);
            entry[0] = red;
            entry[1] = green;
            entry[^1] = (byte)(red ^ green ^ byte.MaxValue);
        }

        return entries;
    }

    /// <summary>Wraps a raw codestream with freely constructed PCLR, CMAP and optional CDEF payloads.</summary>
    /// <param name="source">The raw codestream.</param>
    /// <param name="redGreenBlue">Whether COLR declares RGB rather than grayscale.</param>
    /// <param name="palette">The PCLR payload or empty to omit it.</param>
    /// <param name="mapping">The CMAP payload or empty to omit it.</param>
    /// <param name="definition">The optional CDEF payload.</param>
    /// <returns>The independent image container.</returns>
    internal static byte[] Wrap(ReadOnlySpan<byte> source, bool redGreenBlue, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> mapping, ReadOnlySpan<byte> definition)
    {
        const byte RedGreenBlue = 16;
        const byte Gray = 17;
        return WrapColor(source, [1, 0, 0, 0, 0, 0, redGreenBlue ? RedGreenBlue : Gray], palette, mapping, definition);
    }

    /// <summary>Wraps a codestream with a supplied colour specification and optional channel metadata.</summary>
    /// <param name="source">The raw codestream.</param>
    /// <param name="color">The complete COLR payload.</param>
    /// <param name="palette">The PCLR payload or empty to omit it.</param>
    /// <param name="mapping">The CMAP payload or empty to omit it.</param>
    /// <param name="definition">The optional CDEF payload.</param>
    /// <returns>The JP2 container.</returns>
    internal static byte[] WrapColor(ReadOnlySpan<byte> source, ReadOnlySpan<byte> color, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> mapping, ReadOnlySpan<byte> definition)
    {
        var layout = Jpeg2000Header.ReadSize(source);
        var header = new ArrayBufferWriter<byte>();
        WriteImageHeader(header, layout.Size, layout.Components, source[FirstPrecision]);
        Jp2OpacityInput.WriteBox(header, "colr"u8, color);
        WriteOptionalBox(header, "cdef"u8, definition);
        WriteOptionalBox(header, "pclr"u8, palette);
        WriteOptionalBox(header, "cmap"u8, mapping);

        var output = new ArrayBufferWriter<byte>(source.Length);
        output.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(output, "ftyp"u8, [.. "jp2 "u8, 0, 0, 0, 0, .. "jp2 "u8]);
        Jp2OpacityInput.WriteBox(output, "jp2h"u8, header.WrittenSpan);
        Jp2OpacityInput.WriteBox(output, "jp2c"u8, source);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes the image header before colour and palette declarations.</summary>
    /// <param name="output">The JP2 header buffer.</param>
    /// <param name="size">The reference grid dimensions.</param>
    /// <param name="components">The number of source components.</param>
    /// <param name="precision">The shared SIZ precision byte.</param>
    private static void WriteImageHeader(ArrayBufferWriter<byte> output, ImageSize size, int components, byte precision)
    {
        const int CountOffset = sizeof(uint) + sizeof(uint);
        const byte Jpeg2000Compression = 7;
        Span<byte> image = stackalloc byte[ImageHeaderBytes];
        image.Clear();
        BinaryPrimitives.WriteInt32BigEndian(image, size.Height);
        BinaryPrimitives.WriteInt32BigEndian(image[sizeof(uint)..], size.Width);
        BinaryPrimitives.WriteUInt16BigEndian(image[CountOffset..], (ushort)components);
        image[CountOffset + sizeof(ushort)] = precision;
        image[CountOffset + sizeof(ushort) + sizeof(byte)] = Jpeg2000Compression;
        Jp2OpacityInput.WriteBox(output, "ihdr"u8, image);
    }

    /// <summary>Writes a box when its payload is supplied.</summary>
    /// <param name="output">The JP2 header buffer.</param>
    /// <param name="type">The box type.</param>
    /// <param name="data">The payload.</param>
    private static void WriteOptionalBox(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        if (!data.IsEmpty)
        {
            Jp2OpacityInput.WriteBox(output, type, data);
        }
    }
}
