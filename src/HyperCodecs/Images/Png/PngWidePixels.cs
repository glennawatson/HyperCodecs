// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Png;

/// <summary>Expands reconstructed PNG rows into native-order straight RGBA16 samples.</summary>
internal static class PngWidePixels
{
    /// <summary>The number of channels in one output pixel.</summary>
    internal const int Channels = ImageSize.PixelBytes;

    /// <summary>The index of the blue channel.</summary>
    private const int Blue = 2;

    /// <summary>The index of the alpha channel.</summary>
    private const int Alpha = 3;

    /// <summary>The scale for expanding a byte by replicating its bits (§13.12).</summary>
    private const int ByteScale = 0x101;

    /// <summary>The offset of blue in a palette colour.</summary>
    private const int BlueShift = PngHeader.ByteBits * Blue;

    /// <summary>The offset of alpha in a palette colour.</summary>
    private const int AlphaShift = PngHeader.ByteBits * Alpha;

    /// <summary>Writes the pixels in one pass row at the given sample spacing.</summary>
    /// <param name="source">The reconstructed PNG row.</param>
    /// <param name="target">The output starting at the pass's first column.</param>
    /// <param name="header">The input layout.</param>
    /// <param name="palette">The optional packed RGBA8 palette.</param>
    /// <param name="key">The optional original-precision transparency key.</param>
    /// <param name="width">The number of pixels in the pass row.</param>
    /// <param name="step">The distance between output pixels in words.</param>
    internal static void Write(ReadOnlySpan<byte> source, Span<ushort> target, PngHeader header, ReadOnlySpan<uint> palette, long key, int width, int step)
    {
        if (step == Channels && header.Color == PngHeader.Rgba && header.Depth == PngHeader.WideDepth)
        {
            CopyWords(source, target);
            return;
        }

        if (header.Color == PngHeader.Indexed)
        {
            WriteIndexed(source, target, palette, header.Depth, width, step);
            return;
        }

        if (key == -1)
        {
            var processed = PngWideVectors.Expand(source, target, header, step);
            if (processed == width)
            {
                return;
            }

            source = source[(processed * header.FilterStride)..];
            target = target[(processed * step)..];
            width -= processed;
        }

        WriteSamples(source, target, header, key, width, step);
    }

    /// <summary>Copies an RGBA16 row, converting network-order words (§7.2).</summary>
    /// <param name="source">One complete reconstructed RGBA16 row.</param>
    /// <param name="target">The native-order destination.</param>
    private static void CopyWords(ReadOnlySpan<byte> source, Span<ushort> target)
    {
        var words = MemoryMarshal.Cast<byte, ushort>(source);
        if (BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(words, target);
        }
        else
        {
            words.CopyTo(target);
        }
    }

    /// <summary>Looks up packed indices and expands the palette's eight-bit channels.</summary>
    /// <param name="source">The indexed scanline.</param>
    /// <param name="target">The output starting at the pass's first column.</param>
    /// <param name="palette">The packed RGBA8 entries.</param>
    /// <param name="depth">The bits per index.</param>
    /// <param name="width">The number of indices.</param>
    /// <param name="step">The output step in words.</param>
    private static void WriteIndexed(ReadOnlySpan<byte> source, Span<ushort> target, ReadOnlySpan<uint> palette, int depth, int width, int step)
    {
        for (var x = 0; x < width; x++)
        {
            var pixel = PngPixelFormat.PalettePixel(palette, PngPixelFormat.Sample(source, depth, x));
            var output = target[(x * step)..];
            output[0] = (ushort)((byte)pixel * ByteScale);
            output[1] = (ushort)((byte)(pixel >> PngHeader.ByteBits) * ByteScale);
            output[Blue] = (ushort)((byte)(pixel >> BlueShift) * ByteScale);
            output[Alpha] = (ushort)((byte)(pixel >> AlphaShift) * ByteScale);
        }
    }

    /// <summary>Expands a row of grayscale or RGB pixels not handled by the contiguous vector path.</summary>
    /// <param name="source">The first remaining packed sample.</param>
    /// <param name="target">The output starting at the first remaining pixel.</param>
    /// <param name="header">The input layout.</param>
    /// <param name="key">The optional original-precision transparency key.</param>
    /// <param name="width">The number of remaining pixels.</param>
    /// <param name="step">The output step in words.</param>
    private static void WriteSamples(ReadOnlySpan<byte> source, Span<ushort> target, PngHeader header, long key, int width, int step)
    {
        var depth = header.Depth;
        var scale = ushort.MaxValue / ((1 << depth) - 1);
        var channels = header.Channels;
        for (var x = 0; x < width; x++)
        {
            var index = x * channels;
            var first = PngPixelFormat.Sample(source, depth, index);
            var output = target[(x * step)..];
            if (header.Color is PngHeader.Gray or PngHeader.GrayAlpha)
            {
                var gray = (ushort)(first * scale);
                output[0] = gray;
                output[1] = gray;
                output[Blue] = gray;
                output[Alpha] = header.Color == PngHeader.GrayAlpha
                    ? (ushort)(PngPixelFormat.Sample(source, depth, index + 1) * scale)
                    : KeyAlpha(first, key);
            }
            else
            {
                WriteColor(source, output, header, first, index, scale, key);
            }
        }
    }

    /// <summary>Writes a truecolour pixel, comparing tRNS before scaling (§11.3.2.1).</summary>
    /// <param name="source">The input scanline.</param>
    /// <param name="target">The output pixel.</param>
    /// <param name="header">The truecolour layout.</param>
    /// <param name="red">The unscaled red sample.</param>
    /// <param name="index">The pixel's first sample index.</param>
    /// <param name="scale">The full-range sample multiplier.</param>
    /// <param name="key">The optional RGB transparency key.</param>
    private static void WriteColor(ReadOnlySpan<byte> source, Span<ushort> target, PngHeader header, int red, int index, int scale, long key)
    {
        var depth = header.Depth;
        var green = PngPixelFormat.Sample(source, depth, index + 1);
        var blue = PngPixelFormat.Sample(source, depth, index + Blue);
        target[0] = (ushort)(red * scale);
        target[1] = (ushort)(green * scale);
        target[Blue] = (ushort)(blue * scale);
        target[Alpha] = header.Color == PngHeader.Rgba
            ? (ushort)(PngPixelFormat.Sample(source, depth, index + Alpha) * scale)
            : KeyAlpha(PngPixelFormat.PackKey(red, green, blue), key);
    }

    /// <summary>Converts a colour-key match into a fully transparent alpha channel.</summary>
    /// <param name="value">The original-precision grayscale or packed RGB value.</param>
    /// <param name="key">The optional transparent colour.</param>
    /// <returns>The output alpha.</returns>
    private static ushort KeyAlpha(long value, long key) => value == key ? (ushort)0 : ushort.MaxValue;
}
