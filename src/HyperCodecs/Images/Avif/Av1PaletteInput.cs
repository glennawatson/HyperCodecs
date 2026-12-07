// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Avif;

/// <summary>Validates eight-bit monochrome source pixels and maps them into a luma palette.</summary>
internal static class Av1PaletteInput
{
    /// <summary>The number of bits used to index one group of distinct values.</summary>
    private const int GroupShift = 6;

    /// <summary>The low bits used as a position within a luma group.</summary>
    private const int GroupMask = (1 << GroupShift) - 1;

    /// <summary>The number of distinct eight-bit luma values.</summary>
    private const int LumaValues = byte.MaxValue + 1;

    /// <summary>Reads the sorted opaque grayscale colors, with an unused entry for uniform images.</summary>
    /// <param name="pixels">The packed RGBA input as native words.</param>
    /// <param name="colors">Workspace for at most eight palette entries.</param>
    /// <param name="uniform">Receives true if every pixel has the same luma.</param>
    /// <returns>The number of entries written.</returns>
    /// <exception cref="NotSupportedException">Pixels have color, transparency, or more than eight luma values.</exception>
    internal static int Read(ReadOnlySpan<uint> pixels, Span<byte> colors, out bool uniform)
    {
        var initial = pixels[0];
        var first = ReadLuma(initial);
        var other = pixels[1..].IndexOfAnyExcept(initial);
        uniform = other < 0;
        if (uniform)
        {
            colors[0] = Math.Min(first, (byte)(byte.MaxValue - 1));
            colors[1] = (byte)(colors[0] + 1);
            return Av1Palette.MinColors;
        }

        var otherPixel = pixels[other + 1];
        var second = ReadLuma(otherPixel);
        if (pixels[(other + 1)..].IndexOfAnyExcept(initial, otherPixel) >= 0)
        {
            return Collect(pixels, colors);
        }

        colors[0] = Math.Min(first, second);
        colors[1] = Math.Max(first, second);
        return Av1Palette.MinColors;
    }

    /// <summary>Writes the visible indices and extends each edge to the padded mode grid.</summary>
    /// <param name="pixels">The visible packed RGBA source pixels.</param>
    /// <param name="size">The visible size.</param>
    /// <param name="paddedSize">The coded palette map size.</param>
    /// <param name="colors">The sorted palette lumas.</param>
    /// <param name="map">The padded palette map.</param>
    /// <param name="cancellationToken">Cancels the mapping.</param>
    internal static void Map(ReadOnlySpan<byte> pixels, ImageSize size, ImageSize paddedSize, ReadOnlySpan<byte> colors, Span<byte> map, CancellationToken cancellationToken)
    {
        var stride = size.Width * ImageSize.PixelBytes;
        var lowPixel = PackLuma(colors[0]);
        var binary = colors.Length == Av1Palette.MinColors;
        Span<byte> lookup = binary ? [] : stackalloc byte[LumaValues];
        if (!binary)
        {
            for (var index = 0; index < colors.Length; index++)
            {
                lookup[colors[index]] = (byte)index;
            }
        }

        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indices = map.Slice(row * paddedSize.Width, paddedSize.Width);
            var input = pixels.Slice(row * stride, stride);
            if (binary)
            {
                MapRow(MemoryMarshal.Cast<byte, uint>(input), lowPixel, indices, Vector128.IsHardwareAccelerated);
            }
            else
            {
                MapLookupRow(input, lookup, indices[..size.Width]);
            }

            indices[size.Width..].Fill(indices[size.Width - 1]);
        }

        var lastRow = map.Slice((size.Height - 1) * paddedSize.Width, paddedSize.Width);
        for (var row = size.Height; row < paddedSize.Height; row++)
        {
            lastRow.CopyTo(map[(row * paddedSize.Width)..]);
        }
    }

    /// <summary>Converts validated RGBA words to indices, with a scalar tail and fallback.</summary>
    /// <param name="pixels">The two-colour native-endian packed RGBA row.</param>
    /// <param name="low">The lower palette colour expressed as a native RGBA word.</param>
    /// <param name="indices">Storage for at least one index per pixel.</param>
    /// <param name="vectorize">True to convert complete vector groups before the scalar tail.</param>
    internal static void MapRow(ReadOnlySpan<uint> pixels, uint low, Span<byte> indices, bool vectorize)
    {
        var processed = vectorize ? MapVectors(pixels, low, indices) : 0;
        for (var column = processed; column < pixels.Length; column++)
        {
            indices[column] = pixels[column] == low ? (byte)0 : (byte)1;
        }
    }

    /// <summary>Collects the distinct luma values when the binary scan finds a third color.</summary>
    /// <param name="pixels">The visible RGBA words.</param>
    /// <param name="colors">The palette workspace.</param>
    /// <returns>The number of sorted palette entries.</returns>
    /// <exception cref="NotSupportedException">The raster has more than eight luma values.</exception>
    private static int Collect(ReadOnlySpan<uint> pixels, Span<byte> colors)
    {
        Span<ulong> seen = stackalloc ulong[LumaValues >> GroupShift];
        seen.Clear();
        var count = 0;
        foreach (var pixel in pixels)
        {
            var luma = ReadLuma(pixel);
            ref var group = ref seen[luma >> GroupShift];
            var bit = 1UL << (luma & GroupMask);
            if ((group & bit) != 0)
            {
                continue;
            }

            if (count == colors.Length)
            {
                throw new NotSupportedException("AVIF encoding supports no more than eight distinct grayscale values.");
            }

            group |= bit;
            count++;
        }

        CopySorted(seen, colors);
        return count;
    }

    /// <summary>Enumerates set luma bits in ascending order.</summary>
    /// <param name="seen">The set of luma values present in the image.</param>
    /// <param name="colors">The destination palette.</param>
    private static void CopySorted(ReadOnlySpan<ulong> seen, Span<byte> colors)
    {
        var index = 0;
        for (var group = 0; group < seen.Length; group++)
        {
            var remaining = seen[group];
            while (remaining != 0)
            {
                colors[index] = (byte)((group << GroupShift) + BitOperations.TrailingZeroCount(remaining));
                remaining &= remaining - 1;
                index++;
            }
        }
    }

    /// <summary>Maps one validated grayscale row using its red bytes as luma keys.</summary>
    /// <param name="pixels">The visible RGBA row.</param>
    /// <param name="lookup">Palette indices for every valid luma in the row.</param>
    /// <param name="indices">One index per visible pixel.</param>
    private static void MapLookupRow(ReadOnlySpan<byte> pixels, ReadOnlySpan<byte> lookup, Span<byte> indices)
    {
        for (var column = 0; column < indices.Length; column++)
        {
            indices[column] = lookup[pixels[column * ImageSize.PixelBytes]];
        }
    }

    /// <summary>Maps complete groups of sixteen native-endian pixel words to byte indices.</summary>
    /// <param name="pixels">The visible input row.</param>
    /// <param name="low">The packed lower palette colour.</param>
    /// <param name="indices">The output row.</param>
    /// <returns>The number of pixel indices written.</returns>
    private static int MapVectors(ReadOnlySpan<uint> pixels, uint low, Span<byte> indices)
    {
        ref var source = ref MemoryMarshal.GetReference(pixels);
        ref var output = ref MemoryMarshal.GetReference(indices);
        var lower = Vector128.Create(low);
        var wordCount = Vector128<uint>.Count;
        var half = Vector128<ushort>.Count;
        var group = Vector128<byte>.Count;
        var column = 0;
        for (; column <= pixels.Length - group; column += group)
        {
            var first = Vector128.Narrow(Compare(ref source, column, lower), Compare(ref source, column + wordCount, lower));
            var second = Vector128.Narrow(Compare(ref source, column + half, lower), Compare(ref source, column + half + wordCount, lower));
            Vector128.Narrow(first, second).StoreUnsafe(ref output, (nuint)column);
        }

        return column;
    }

    /// <summary>Converts four pixel words to zero for the lower colour or one for the upper colour.</summary>
    /// <param name="source">The start of the input row.</param>
    /// <param name="offset">The pixel offset of the group.</param>
    /// <param name="low">The lower colour repeated in all lanes.</param>
    /// <returns>The four palette indices as words.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Compare(ref uint source, int offset, Vector128<uint> low) =>
        ~Vector128.Equals(Vector128.LoadUnsafe(ref source, (nuint)offset), low) & Vector128.Create(1U);

    /// <summary>Constructs a native word for an opaque pixel with three equal colour channels.</summary>
    /// <param name="luma">The eight-bit grayscale value.</param>
    /// <returns>The native-endian RGBA word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint PackLuma(byte luma) => MemoryMarshal.Read<uint>([luma, luma, luma, byte.MaxValue]);

    /// <summary>Checks that the supplied RGBA word is opaque grayscale and returns its luma.</summary>
    /// <param name="pixel">The native-endian packed RGBA word.</param>
    /// <returns>The common value of its red, green and blue samples.</returns>
    /// <exception cref="NotSupportedException">The samples are not all equal or the pixel is not opaque.</exception>
    private static byte ReadLuma(uint pixel)
    {
        const int LeadingByteShift = 24;
        var luma = (byte)(BitConverter.IsLittleEndian ? pixel : pixel >> LeadingByteShift);
        if (pixel != PackLuma(luma))
        {
            throw new NotSupportedException("AVIF encoding supports only opaque grayscale pixels.");
        }

        return luma;
    }
}
