// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Tga;

namespace HyperCodecs.Images.Png;

/// <summary>Applies PNG transparency before reducing sample precision and writes straight BGRA.</summary>
internal static class PngRasterAlpha
{
    /// <summary>The third colour channel within a truecolour sample.</summary>
    private const int Blue = 2;

    /// <summary>The alpha channel within a four-channel sample.</summary>
    private const int Alpha = 3;

    /// <summary>The location of alpha in a packed four-byte pixel.</summary>
    private const int AlphaShift = PngHeader.ByteBits * Alpha;

    /// <summary>The green and alpha channels, which remain in place when swapping colour order.</summary>
    private const uint GreenAlpha = 0xFF00_FF00;

    /// <summary>The blue channel of a packed palette entry.</summary>
    private const uint PaletteBlue = 0x00FF_0000;

    /// <summary>Writes a reconstructed scanline in blue-first straight-alpha order.</summary>
    /// <param name="source">The reconstructed PNG samples.</param>
    /// <param name="row">The full output row.</param>
    /// <param name="output">The output format and original-precision transparency key.</param>
    /// <param name="palette">The packed RGBA entries.</param>
    /// <param name="scanline">The output positions of the pass samples.</param>
    internal static void Write(ReadOnlySpan<byte> source, Span<byte> row, in PngDecodedRaster output, ReadOnlySpan<uint> palette, PngPassScanline scanline)
    {
        var target = row[(scanline.X * ImageSize.PixelBytes)..];
        if (output.Header.Color == PngHeader.RedGreenBlueAlpha)
        {
            WriteRedGreenBlueAlpha(source, target, output.Header.Depth, scanline);
            return;
        }

        if (output.Header.Color == PngHeader.GrayAlpha)
        {
            PngRasterGrayAlpha.Write(source, target, output.Header.Depth, scanline.Step);
            return;
        }

        var step = scanline.Step * ImageSize.PixelBytes;
        for (var x = 0; x < scanline.Width; x++)
        {
            var pixel = Read(source, in output, palette, x * output.Header.Channels);
            BinaryPrimitives.WriteUInt32LittleEndian(target[(x * step)..], pixel);
        }
    }

    /// <summary>Swaps colour order and discards low bytes in one pass when the pixels are contiguous.</summary>
    /// <param name="source">The original RGBA samples.</param>
    /// <param name="target">The BGRA output beginning with the first pixel of this pass.</param>
    /// <param name="depth">The original channel precision.</param>
    /// <param name="scanline">The number and spacing of samples.</param>
    private static void WriteRedGreenBlueAlpha(ReadOnlySpan<byte> source, Span<byte> target, int depth, PngPassScanline scanline)
    {
        var sampleBytes = depth / PngHeader.ByteBits;
        if (scanline.Step != 1)
        {
            WriteRedGreenBlueAlphaPixels(source, target, sampleBytes, scanline.Step * ImageSize.PixelBytes);
            return;
        }

        target = target[..(scanline.Width * ImageSize.PixelBytes)];
        if (sampleBytes == 1)
        {
            TgaBlueGreenRed.SwapRedBlue(source, target);
            return;
        }

        if (Vector128.IsHardwareAccelerated)
        {
            while (source.Length >= PngRasterRows.WideBlockBytes)
            {
                var redGreenBlueAlpha = PngRasterRows.ReadHighBytes(source);
                Vector128.Shuffle(redGreenBlueAlpha, PackedRedGreenBlueAlphaSamples.RedBlueSwap).StoreUnsafe(ref MemoryMarshal.GetReference(target));
                source = source[PngRasterRows.WideBlockBytes..];
                target = target[Vector128<byte>.Count..];
            }
        }

        WriteRedGreenBlueAlphaPixels(source, target, sizeof(ushort), ImageSize.PixelBytes);
    }

    /// <summary>Writes the high bytes at each pass position without unpacking full-width samples.</summary>
    /// <param name="source">The adjacent original RGBA samples.</param>
    /// <param name="target">The output beginning with the first pixel of the pass.</param>
    /// <param name="sampleBytes">The original bytes per channel.</param>
    /// <param name="step">The distance in bytes between output pixels of this pass.</param>
    private static void WriteRedGreenBlueAlphaPixels(ReadOnlySpan<byte> source, Span<byte> target, int sampleBytes, int step)
    {
        var sourceStride = ImageSize.PixelBytes * sampleBytes;
        var blue = Blue * sampleBytes;
        var alpha = Alpha * sampleBytes;
        var destination = 0;
        for (var offset = 0; offset < source.Length; offset += sourceStride)
        {
            var pixel = Pack(source[offset + blue], source[offset + sampleBytes], source[offset], source[offset + alpha]);
            BinaryPrimitives.WriteUInt32LittleEndian(target[destination..], pixel);
            destination += step;
        }
    }

    /// <summary>Reads one pixel, resolving any transparency in the original sample domain (PNG 11.3.2.1).</summary>
    /// <param name="source">The reconstructed row.</param>
    /// <param name="output">The layout and transparency key.</param>
    /// <param name="palette">The packed RGBA entries.</param>
    /// <param name="index">The first sample in the pixel.</param>
    /// <returns>The pixel in BGRA byte order.</returns>
    private static uint Read(ReadOnlySpan<byte> source, in PngDecodedRaster output, ReadOnlySpan<uint> palette, int index)
    {
        var header = output.Header;
        var first = PngPixelFormat.Sample(source, header.Depth, index);
        switch (header.Color)
        {
            case PngHeader.Indexed:
            {
                var redGreenBlueAlpha = PngPixelFormat.PalettePixel(palette, first);
                return (redGreenBlueAlpha & GreenAlpha) | ((redGreenBlueAlpha & PaletteBlue) >> PngHeader.WideDepth) | ((redGreenBlueAlpha & byte.MaxValue) << PngHeader.WideDepth);
            }

            case PngHeader.Gray:
            {
                var gray = Reduce(first, header.Depth);
                return Pack(gray, gray, gray, Opacity(first, output.Key));
            }

            default:
            {
                return ReadColor(source, in output, index, first);
            }
        }
    }

    /// <summary>Matches a truecolour key before rounding or discarding any colour bits.</summary>
    /// <param name="source">The reconstructed row.</param>
    /// <param name="output">The layout and transparency key.</param>
    /// <param name="index">The index of the red sample.</param>
    /// <param name="red">The previously read red sample.</param>
    /// <returns>The four-byte straight-alpha pixel.</returns>
    private static uint ReadColor(ReadOnlySpan<byte> source, in PngDecodedRaster output, int index, int red)
    {
        var depth = output.Header.Depth;
        var green = PngPixelFormat.Sample(source, depth, index + 1);
        var blue = PngPixelFormat.Sample(source, depth, index + Blue);
        var alpha = Opacity(PngPixelFormat.PackKey(red, green, blue), output.Key);
        return Pack(Reduce(blue, depth), Reduce(green, depth), Reduce(red, depth), alpha);
    }

    /// <summary>Rescales sub-byte samples and uses the high byte of a 16-bit sample (PNG 13.12).</summary>
    /// <param name="value">The unsigned sample value.</param>
    /// <param name="depth">The original sample width.</param>
    /// <returns>The eight-bit sample.</returns>
    private static byte Reduce(int value, int depth) => depth switch
    {
        PngHeader.ByteBits => (byte)value,
        PngHeader.WideDepth => (byte)(value >> PngHeader.ByteBits),
        _ => (byte)(value * (byte.MaxValue / ((1 << depth) - 1))),
    };

    /// <summary>Maps a color-key match to a fully transparent pixel.</summary>
    /// <param name="value">The original samples.</param>
    /// <param name="key">The original transparency key or -1 when absent.</param>
    /// <returns>The straight opacity byte.</returns>
    private static byte Opacity(long value, long key) => value == key ? (byte)0 : byte.MaxValue;

    /// <summary>Packs four straight channels in BGRA order.</summary>
    /// <param name="blue">The blue byte.</param>
    /// <param name="green">The green byte.</param>
    /// <param name="red">The red byte.</param>
    /// <param name="alpha">The opacity byte.</param>
    /// <returns>The little-endian BGRA pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Pack(byte blue, byte green, byte red, byte alpha) =>
        blue | ((uint)green << PngHeader.ByteBits) | ((uint)red << PngHeader.WideDepth) | ((uint)alpha << AlphaShift);
}
