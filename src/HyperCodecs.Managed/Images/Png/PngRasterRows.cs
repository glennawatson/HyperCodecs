// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Converts reconstructed PNG samples directly into packed display rows.</summary>
internal static class PngRasterRows
{
    /// <summary>The number of input bytes in a two-vector downsampling block.</summary>
    internal const int WideBlockBytes = 2 * 16;

    /// <summary>Writes the pixels from a complete or an Adam7 scanline.</summary>
    /// <param name="source">The reconstructed PNG samples.</param>
    /// <param name="row">The beginning of the caller's full raster row.</param>
    /// <param name="output">The output mode and original sample layout.</param>
    /// <param name="palette">The packed RGBA entries.</param>
    /// <param name="scanline">The output positions of the pass samples.</param>
    internal static void Write(ReadOnlySpan<byte> source, Span<byte> row, in PngDecodedRaster output, ReadOnlySpan<uint> palette, PngPassScanline scanline)
    {
        switch (output.Mode)
        {
            case PngRowMode.Gray8:
            {
                WriteGray(source, row, output.Header.Depth, scanline);
                break;
            }

            case PngRowMode.RedGreenBlue24:
            {
                WriteRedGreenBlue(source, row, output.Header, palette, scanline);
                break;
            }

            default:
            {
                PngRasterAlpha.Write(source, row, in output, palette, scanline);
                break;
            }
        }
    }

    /// <summary>Obtains the 16 high bytes from 32 big-endian sample bytes (PNG 13.12).</summary>
    /// <param name="source">At least two vectors of 16-bit samples.</param>
    /// <returns>The high byte from each sample, in input order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> ReadHighBytes(ReadOnlySpan<byte> source)
    {
        ref var start = ref MemoryMarshal.GetReference(source);
        return VectorUnzip.EvenLanes(Vector128.LoadUnsafe(ref start), Vector128.LoadUnsafe(ref start, (nuint)Vector128<byte>.Count));
    }

    /// <summary>Expands low-bit grayscale or downscales sixteen-bit grayscale.</summary>
    /// <param name="source">The reconstructed grayscale samples.</param>
    /// <param name="row">The full output row.</param>
    /// <param name="depth">The original sample depth.</param>
    /// <param name="scanline">The output positions of the pass samples.</param>
    private static void WriteGray(ReadOnlySpan<byte> source, Span<byte> row, int depth, PngPassScanline scanline)
    {
        if (depth == PngHeader.WideDepth)
        {
            WriteWide(source, row, 1, scanline);
            return;
        }

        var scale = byte.MaxValue / ((1 << depth) - 1);
        var target = scanline.X;
        for (var x = 0; x < scanline.Width; x++)
        {
            row[target] = (byte)(PngPixelFormat.Sample(source, depth, x) * scale);
            target += scanline.Step;
        }
    }

    /// <summary>Writes opaque palette entries or high bytes of truecolour samples.</summary>
    /// <param name="source">The reconstructed samples.</param>
    /// <param name="row">The full output row.</param>
    /// <param name="header">The image sample layout.</param>
    /// <param name="palette">The packed RGBA entries for indexed colour.</param>
    /// <param name="scanline">The output positions of the pass samples.</param>
    private static void WriteRedGreenBlue(ReadOnlySpan<byte> source, Span<byte> row, PngHeader header, ReadOnlySpan<uint> palette, PngPassScanline scanline)
    {
        const int Channels = PackedRedGreenBlueSamples.PixelBytes;
        if (header.Color != PngHeader.Indexed)
        {
            WriteWide(source, row, Channels, scanline);
            return;
        }

        var step = scanline.Step * Channels;
        var target = scanline.X * Channels;
        if (header.Depth == PngHeader.ByteBits)
        {
            foreach (var index in source)
            {
                WritePaletteRedGreenBlue(row, target, PngPixelFormat.PalettePixel(palette, index));
                target += step;
            }

            return;
        }

        for (var x = 0; x < scanline.Width; x++)
        {
            var index = PngPixelFormat.Sample(source, header.Depth, x);
            WritePaletteRedGreenBlue(row, target, PngPixelFormat.PalettePixel(palette, index));
            target += step;
        }
    }

    /// <summary>Writes the three colour bytes without touching the following pixel or stride padding.</summary>
    /// <param name="row">The caller's output row.</param>
    /// <param name="offset">The start of the destination pixel.</param>
    /// <param name="redGreenBlueAlpha">The packed palette entry.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WritePaletteRedGreenBlue(Span<byte> row, int offset, uint redGreenBlueAlpha)
    {
        const int Blue = PackedRedGreenBlueSamples.PixelBytes - 1;
        row[offset] = (byte)redGreenBlueAlpha;
        row[offset + 1] = (byte)(redGreenBlueAlpha >> PngHeader.ByteBits);
        row[offset + Blue] = (byte)(redGreenBlueAlpha >> PngHeader.WideDepth);
    }

    /// <summary>Discards the low byte of each 16-bit PNG channel (13.12).</summary>
    /// <param name="source">The adjacent big-endian samples.</param>
    /// <param name="row">The complete output row.</param>
    /// <param name="channels">The number of channel bytes written per pixel.</param>
    /// <param name="scanline">The output positions of the pass pixels.</param>
    private static void WriteWide(ReadOnlySpan<byte> source, Span<byte> row, int channels, PngPassScanline scanline)
    {
        var output = row[(scanline.X * channels)..];
        if (scanline.Step == 1)
        {
            WriteWideContiguous(source, output[..(scanline.Width * channels)]);
            return;
        }

        var input = 0;
        var step = scanline.Step * channels;
        for (var x = 0; x < scanline.Width; x++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                output[(x * step) + channel] = source[input];
                input += sizeof(ushort);
            }
        }
    }

    /// <summary>Decimates a row of adjacent 16-bit samples without a staging buffer.</summary>
    /// <param name="source">The big-endian samples.</param>
    /// <param name="target">The exact destination for their high bytes.</param>
    private static void WriteWideContiguous(ReadOnlySpan<byte> source, Span<byte> target)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            while (source.Length >= WideBlockBytes)
            {
                ReadHighBytes(source).StoreUnsafe(ref MemoryMarshal.GetReference(target));
                source = source[WideBlockBytes..];
                target = target[Vector128<byte>.Count..];
            }
        }

        for (var index = 0; index < target.Length; index++)
        {
            target[index] = source[index * sizeof(ushort)];
        }
    }
}
