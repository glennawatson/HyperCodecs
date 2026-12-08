// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.SunRaster;

/// <summary>Converts stored Sun rasterfile pixels to packed RGBA8.</summary>
internal static class SunRasterPixels
{
    /// <summary>The maximum number of entries in a Sun rasterfile colour map.</summary>
    internal const int MaximumColors = 1 << SunRasterHeader.ByteDepth;

    /// <summary>The number of bits before the blue output channel.</summary>
    private const int BlueShift = 16;

    /// <summary>The number of bits before the alpha output channel.</summary>
    private const int AlphaShift = 24;

    /// <summary>The final offset in a colour triplet.</summary>
    private const int LastColor = SunRasterHeader.ColorPlanes - 1;

    /// <summary>Builds the colour table, or the default white-to-black bilevel and grayscale tables.</summary>
    /// <param name="map">The contiguous red, green and blue planes, if present.</param>
    /// <param name="depth">The source bits per pixel.</param>
    /// <param name="palette">The buffer for converted RGBA entries.</param>
    /// <returns>The number of valid palette entries.</returns>
    internal static int FillPalette(ReadOnlySpan<byte> map, int depth, Span<uint> palette)
    {
        if (!map.IsEmpty)
        {
            var count = map.Length / SunRasterHeader.ColorPlanes;
            var green = map[count..];
            var blue = map[(map.Length - count)..];
            for (var index = 0; index < count; index++)
            {
                palette[index] = Pack(map[index], green[index], blue[index]);
            }

            return count;
        }

        var maximumIndex = (1 << depth) - 1;
        var scale = byte.MaxValue / maximumIndex;
        for (var index = 0; index <= maximumIndex; index++)
        {
            var value = (byte)((depth == SunRasterHeader.MonochromeDepth ? maximumIndex - index : index) * scale);
            palette[index] = Pack(value, value, value);
        }

        return maximumIndex + 1;
    }

    /// <summary>Converts one stored scanline, excluding its alignment padding.</summary>
    /// <param name="source">The stored row bytes.</param>
    /// <param name="destination">The packed RGBA pixels to fill.</param>
    /// <param name="header">The stored scanline layout.</param>
    /// <param name="palette">The valid entries for indexed images.</param>
    internal static void ConvertRow(ReadOnlySpan<byte> source, Span<uint> destination, SunRasterHeader header, ReadOnlySpan<uint> palette)
    {
        switch (header.Depth)
        {
            case SunRasterHeader.ByteDepth:
            {
                ConvertByteIndices(source, destination, palette);
                break;
            }

            case SunRasterHeader.MonochromeDepth or SunRasterHeader.NibbleDepth:
            {
                ConvertPackedIndices(source, destination, header.Depth, palette);
                break;
            }

            default:
            {
                ConvertTrueColor(source, destination, header.Depth / SunRasterHeader.ByteDepth, header.Encoding == SunRasterHeader.RedGreenBlue, Vector128.IsHardwareAccelerated);
                break;
            }
        }
    }

    /// <summary>Reads RGB or BGR triplets, ignoring the leading spare byte in a 32-bit pixel.</summary>
    /// <param name="source">The stored row bytes.</param>
    /// <param name="destination">The packed RGBA pixels to fill.</param>
    /// <param name="pixelBytes">The stored bytes per pixel.</param>
    /// <param name="redFirst">Whether the first colour byte is red.</param>
    /// <param name="vectorize">Whether to convert the leading pixels with vectors.</param>
    internal static void ConvertTrueColor(ReadOnlySpan<byte> source, Span<uint> destination, int pixelBytes, bool redFirst, bool vectorize)
    {
        var red = redFirst ? 0 : LastColor;
        var blue = LastColor - red;
        var converted = vectorize ? SunRasterColorVectors.Convert(source, destination, pixelBytes, redFirst) : 0;
        var input = (converted * pixelBytes) + (pixelBytes - SunRasterHeader.ColorPlanes);
        for (var index = converted; index < destination.Length; index++)
        {
            destination[index] = Pack(source[input + red], source[input + 1], source[input + blue]);
            input += pixelBytes;
        }
    }

    /// <summary>Expands one-byte palette indices.</summary>
    /// <param name="source">The stored row bytes.</param>
    /// <param name="destination">The packed RGBA pixels to fill.</param>
    /// <param name="palette">The valid palette entries.</param>
    private static void ConvertByteIndices(ReadOnlySpan<byte> source, Span<uint> destination, ReadOnlySpan<uint> palette)
    {
        source = source[..destination.Length];
        for (var index = 0; index < source.Length; index++)
        {
            destination[index] = Lookup(palette, source[index]);
        }
    }

    /// <summary>Expands bilevel or nibble indices from the most significant bits first.</summary>
    /// <param name="source">The stored row bytes.</param>
    /// <param name="destination">The packed RGBA pixels to fill.</param>
    /// <param name="depth">The bits per palette index.</param>
    /// <param name="palette">The valid palette entries.</param>
    private static void ConvertPackedIndices(ReadOnlySpan<byte> source, Span<uint> destination, int depth, ReadOnlySpan<uint> palette)
    {
        var perByte = SunRasterHeader.ByteDepth / depth;
        var mask = (1 << depth) - 1;
        var highShift = SunRasterHeader.ByteDepth - depth;
        var written = 0;
        for (var input = 0; written < destination.Length; input++)
        {
            var packed = source[input];
            var count = Math.Min(perByte, destination.Length - written);
            for (var index = 0; index < count; index++)
            {
                destination[written + index] = Lookup(palette, (packed >> (highShift - (index * depth))) & mask);
            }

            written += count;
        }
    }

    /// <summary>Rejects a palette index outside the stored colour map.</summary>
    /// <param name="palette">The valid palette entries.</param>
    /// <param name="index">The stored index.</param>
    /// <returns>The matching RGBA value.</returns>
    /// <exception cref="InvalidDataException">The stored index has no colour in the map.</exception>
    private static uint Lookup(ReadOnlySpan<uint> palette, int index) => index < palette.Length
        ? palette[index]
        : throw new InvalidDataException("The Sun rasterfile palette index is out of range.");

    /// <summary>Packs opaque colour in native word order for a byte-addressed RGBA destination.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The native-endian word whose bytes are in RGBA order.</returns>
    private static uint Pack(byte red, byte green, byte blue)
    {
        var pixel = (uint)red | ((uint)green << SunRasterHeader.ByteDepth) | ((uint)blue << BlueShift) | ((uint)byte.MaxValue << AlphaShift);
        return NativeWords.Reorder(pixel);
    }
}
