// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Builds simple classic TIFF pages with independent strip or tile payloads.</summary>
internal static class TiffBilevelFixture
{
    /// <summary>The offset of the first classic TIFF directory.</summary>
    private const int DirectoryOffset = sizeof(ulong);

    /// <summary>The TIFF magic number with little-endian byte order.</summary>
    private const uint Signature = 0x002A4949;

    /// <summary>The TIFF PackBits compression identifier.</summary>
    private const uint PackBits = 32_773;

    /// <summary>The baseline tile width and height.</summary>
    private const int TileSide = 16;

    /// <summary>The strip height used to exercise partial final strips.</summary>
    private const int RowsPerStrip = 7;

    /// <summary>The test page width, including a clipped right edge.</summary>
    private const int Width = 81;

    /// <summary>The test page height, including a clipped bottom edge.</summary>
    private const int Height = 19;

    /// <summary>Gets the test page dimensions.</summary>
    internal static ImageSize Size => new(Width, Height);

    /// <summary>Writes an uncompressed or literal PackBits fixture from known white-is-one rows.</summary>
    /// <param name="white">The expected full-resolution packed rows.</param>
    /// <param name="tiled">Whether to write padded tiles instead of strips.</param>
    /// <param name="packBits">Whether to code each stored row as one PackBits literal.</param>
    /// <param name="whiteIsZero">The polarity to record in the wire image.</param>
    /// <param name="leastSignificantBitFirst">Whether to put the first pixel in the low bit.</param>
    /// <returns>The complete classic TIFF file.</returns>
    internal static byte[] Build(ReadOnlySpan<byte> white, bool tiled, bool packBits, bool whiteIsZero, bool leastSignificantBitFirst)
    {
        const int StripEntries = 9;
        var fieldCount = tiled ? StripEntries + 1 : StripEntries;
        var width = tiled ? TileSide : Size.Width;
        var height = tiled ? TileSide : RowsPerStrip;
        var across = ((Size.Width - 1) / width) + 1;
        var segments = across * (((Size.Height - 1) / height) + 1);
        var offsets = DirectoryOffset + sizeof(ushort) + (fieldCount * ClassicTiffFields.EntryBytes) + sizeof(uint);
        var lengths = offsets + (segments * sizeof(uint));
        var pixels = lengths + (segments * sizeof(uint));
        var stride = ImageSize.BilevelRowBytes(width);
        var codedStride = stride + (packBits ? 1 : 0);
        var literalCount = (byte)(stride - 1);

        // This fixture uses the wire convention that reverses each compressed byte in FillOrder 2.
        var packBitsCode = leastSignificantBitFirst ? ReverseByte(literalCount) : literalCount;
        var output = new byte[pixels + (codedStride * height * segments)];
        BinaryPrimitives.WriteUInt32LittleEndian(output, Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(sizeof(uint)), DirectoryOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(DirectoryOffset), (ushort)fieldCount);
        WriteFields(output.AsSpan(DirectoryOffset + sizeof(ushort)), new(width, height, tiled, packBits, whiteIsZero, leastSignificantBitFirst, segments, offsets, lengths));

        for (var index = 0; index < segments; index++)
        {
            var top = (index / across) * height;
            var left = (index % across) * width;
            var rows = tiled ? height : Math.Min(height, Size.Height - top);
            BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(offsets + (index * sizeof(uint))), (uint)pixels);
            BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(lengths + (index * sizeof(uint))), (uint)(rows * codedStride));
            for (var y = top; y < top + rows; y++)
            {
                if (packBits)
                {
                    output[pixels] = packBitsCode;
                    pixels++;
                }

                WriteRow(white, output.AsSpan(pixels, stride), new(left, y, whiteIsZero, leastSignificantBitFirst));
                pixels += stride;
            }
        }

        return output;
    }

    /// <summary>Tests one visible bit in the expected raster.</summary>
    /// <param name="packed">The known white-is-one raster.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    /// <returns>Whether the sample is white.</returns>
    internal static bool IsWhite(ReadOnlySpan<byte> packed, int x, int y)
    {
        const int Bits = TiffSampleLayout.ByteBits;
        return (packed[(y * ImageSize.BilevelRowBytes(Size.Width)) + (x / Bits)] & (1 << (Bits - 1 - (x % Bits)))) != 0;
    }

    /// <summary>Writes the fields needed for the chosen organization and bit encoding.</summary>
    /// <param name="entries">The first entry.</param>
    /// <param name="format">The directory field values.</param>
    private static void WriteFields(Span<byte> entries, in TiffBilevelFixtureFormat format)
    {
        const uint LeastSignificantBitFirst = 2;
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Width, TiffFieldType.Long, 1, (uint)Size.Width);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Height, TiffFieldType.Long, 1, (uint)Size.Height);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.BitsPerSample, TiffFieldType.Short, 1, 1);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Compression, TiffFieldType.Short, 1, format.PackBits ? PackBits : TiffCompression.Uncompressed);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Photometric, TiffFieldType.Short, 1, format.WhiteIsZero ? 0U : 1U);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.FillOrder, TiffFieldType.Short, 1, format.LeastSignificantBitFirst ? LeastSignificantBitFirst : 1U);
        if (format.Tiled)
        {
            entries = ClassicTiffFields.WriteEntry(entries, TiffTag.TileWidth, TiffFieldType.Long, 1, (uint)format.Width);
            entries = ClassicTiffFields.WriteEntry(entries, TiffTag.TileHeight, TiffFieldType.Long, 1, (uint)format.Height);
            entries = ClassicTiffFields.WriteEntry(entries, TiffTag.TileOffsets, TiffFieldType.Long, (uint)format.Segments, (uint)format.Offsets);
            _ = ClassicTiffFields.WriteEntry(entries, TiffTag.TileByteCounts, TiffFieldType.Long, (uint)format.Segments, (uint)format.Lengths);
        }
        else
        {
            entries = ClassicTiffFields.WriteEntry(entries, TiffTag.StripOffsets, TiffFieldType.Long, (uint)format.Segments, (uint)format.Offsets);
            entries = ClassicTiffFields.WriteEntry(entries, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)format.Height);
            _ = ClassicTiffFields.WriteEntry(entries, TiffTag.StripByteCounts, TiffFieldType.Long, (uint)format.Segments, (uint)format.Lengths);
        }
    }

    /// <summary>Writes stored samples one bit at a time, with nonzero visible-edge padding.</summary>
    /// <param name="white">The known white-is-one raster.</param>
    /// <param name="row">The stored segment row.</param>
    /// <param name="placement">The wire position and representation of the row.</param>
    private static void WriteRow(ReadOnlySpan<byte> white, Span<byte> row, TiffBilevelFixtureRow placement)
    {
        const int Bits = TiffSampleLayout.ByteBits;
        for (var index = 0; index < row.Length * Bits; index++)
        {
            var x = placement.X + index;
            var set = placement.Y >= Size.Height || x >= Size.Width || IsWhite(white, x, placement.Y);
            var bit = placement.LeastSignificantBitFirst ? index % Bits : Bits - 1 - (index % Bits);
            if (set != placement.WhiteIsZero)
            {
                row[index / Bits] |= (byte)(1 << bit);
            }
        }
    }

    /// <summary>Writes a fixture control byte in least-significant-bit-first order.</summary>
    /// <param name="value">The normal PackBits control byte.</param>
    /// <returns>The byte with its bit positions reversed.</returns>
    private static byte ReverseByte(byte value)
    {
        var reversed = 0;
        for (var bit = 0; bit < TiffSampleLayout.ByteBits; bit++)
        {
            reversed = (reversed << 1) | ((value >> bit) & 1);
        }

        return (byte)reversed;
    }
}
