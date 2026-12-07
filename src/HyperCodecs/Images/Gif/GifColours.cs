// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Images.Bmp;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Images.Gif;

/// <summary>Builds packed RGBA lookup tables for indexed GIF pixels.</summary>
internal static class GifColours
{
    /// <summary>The byte count of a stored RGB entry.</summary>
    internal const int EntryBytes = 3;

    /// <summary>The largest colour table allowed in GIF.</summary>
    internal const int MaxColours = 256;

    /// <summary>The shift of the green component in an RGBA word.</summary>
    private const int GreenShift = 8;

    /// <summary>The shift of the blue component in an RGBA word.</summary>
    private const int BlueShift = 16;

    /// <summary>The shift of the alpha component in an RGBA word.</summary>
    private const int AlphaShift = 24;

    /// <summary>The first default entry after black and white.</summary>
    private const int FirstGreyIndex = 2;

    /// <summary>Reads an active colour table or builds the default for a stream without a colour table.</summary>
    /// <param name="table">The RGB entries; empty when absent.</param>
    /// <param name="colours">The scratch space for the RGBA entries.</param>
    /// <param name="transparentIndex">The entry to write with zero alpha, or -1 when absent.</param>
    /// <param name="minimumWidth">The minimum LZW symbol width in bits.</param>
    /// <returns>The packed RGBA entries.</returns>
    internal static ReadOnlySpan<uint> Read(ReadOnlySpan<byte> table, Span<uint> colours, int transparentIndex, int minimumWidth)
    {
        var count = table.IsEmpty ? 1 << minimumWidth : table.Length / EntryBytes;
        if (table.IsEmpty)
        {
            FillDefault(colours[..count]);
        }
        else
        {
            PngPixelFormat.ExpandRgb(table, MemoryMarshal.AsBytes(colours[..count]), Ssse3.IsSupported || AdvSimd.Arm64.IsSupported);
        }

        if ((uint)transparentIndex < (uint)count)
        {
            colours[transparentIndex] = 0;
        }

        return colours[..count];
    }

    /// <summary>Builds a native BGRA palette and preserves the RGB channels of the transparent entry.</summary>
    /// <param name="table">The stored RGB entries, or an empty span for a default table.</param>
    /// <param name="colours">Scratch space for the packed palette.</param>
    /// <param name="transparentIndex">The entry with zero alpha, or -1 when absent.</param>
    /// <param name="minimumWidth">The GIF LZW minimum code width.</param>
    /// <param name="clampIndices">Whether out-of-range indices use the final RGB entry.</param>
    /// <returns>The packed BGRA palette.</returns>
    internal static ReadOnlySpan<uint> ReadBgra(ReadOnlySpan<byte> table, Span<uint> colours, int transparentIndex, int minimumWidth, bool clampIndices)
    {
        const int AlphaByte = ImageSize.PixelBytes - 1;
        var count = table.IsEmpty ? 1 << minimumWidth : table.Length / EntryBytes;
        var activeColours = colours[..count];
        if (table.IsEmpty)
        {
            FillDefault(activeColours);
        }
        else
        {
            // The same red-blue shuffle converts BGR to RGBA and RGB to BGRA.
            BmpBgrRows.Decode(table, MemoryMarshal.AsBytes(activeColours), EntryBytes, BmpBgrRows.IsShuffleAccelerated);
        }

        if (clampIndices)
        {
            colours[count..].Fill(activeColours[^1]);
        }

        var palette = clampIndices ? colours : activeColours;
        if ((uint)transparentIndex < (uint)palette.Length)
        {
            MemoryMarshal.AsBytes(palette)[(transparentIndex * ImageSize.PixelBytes) + AlphaByte] = 0;
        }

        return palette;
    }

    /// <summary>Writes the fallback palette directly in the three-byte RGB pixel layout.</summary>
    /// <param name="colours">The number of palette entries allowed by the minimum code width.</param>
    internal static void FillDefaultRgb(Span<GifRgb24> colours)
    {
        colours[0] = default;
        colours[1] = new(byte.MaxValue, byte.MaxValue, byte.MaxValue);
        for (var i = FirstGreyIndex; i < colours.Length; i++)
        {
            var grey = (byte)i;
            colours[i] = new(grey, grey, grey);
        }
    }

    /// <summary>Reads the logical screen background for an image that does not cover the canvas.</summary>
    /// <param name="table">The global RGB colour table.</param>
    /// <param name="index">The screen background index.</param>
    /// <param name="transparentIndex">The transparent image index, or -1 when absent.</param>
    /// <returns>The packed RGBA background.</returns>
    internal static uint ReadBackground(ReadOnlySpan<byte> table, int index, int transparentIndex) =>
        transparentIndex >= 0 || index >= table.Length / EntryBytes ? 0 : ReadEntry(table[(index * EntryBytes)..]);

    /// <summary>Fills the GIF89a default table, beginning with black and white for monochrome images.</summary>
    /// <param name="colours">The entries to fill.</param>
    private static void FillDefault(Span<uint> colours)
    {
        colours[0] = Pack(0, 0, 0);
        colours[1] = uint.MaxValue;
        for (var index = FirstGreyIndex; index < colours.Length; index++)
        {
            var grey = (byte)index;
            colours[index] = Pack(grey, grey, grey);
        }
    }

    /// <summary>Reads one stored RGB triplet.</summary>
    /// <param name="entry">The bytes starting at the triplet.</param>
    /// <returns>The packed RGBA colour.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadEntry(ReadOnlySpan<byte> entry) => Pack(entry[0], entry[1], entry[sizeof(ushort)]);

    /// <summary>Packs opaque colour channels in RGBA byte order on the current platform.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The packed RGBA colour.</returns>
    private static uint Pack(byte red, byte green, byte blue)
    {
        var colour = red | ((uint)green << GreenShift) | ((uint)blue << BlueShift) | ((uint)byte.MaxValue << AlphaShift);
        return BitConverter.IsLittleEndian ? colour : BinaryPrimitives.ReverseEndianness(colour);
    }
}
