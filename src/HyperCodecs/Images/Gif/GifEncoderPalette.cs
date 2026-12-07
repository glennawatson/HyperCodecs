// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Maps a GIF's exact RGBA colours to its palette indices without a heap dictionary.</summary>
internal ref struct GifEncoderPalette
{
    /// <summary>The power-of-two lookup size, keeping the table at most half full.</summary>
    internal const int Slots = GifColours.MaxColours * 2;

    /// <summary>The bit offset of the green channel in a little-endian RGBA word.</summary>
    private const int GreenShift = 8;

    /// <summary>The bit offset of the blue channel in a little-endian RGBA word.</summary>
    private const int BlueShift = 16;

    /// <summary>The bits holding opacity in a little-endian RGBA word.</summary>
    private const uint AlphaMask = 0xFF000000;

    /// <summary>The upper bits used to index the palette hash table.</summary>
    private const int HashShift = 23;

    /// <summary>The multiplier for mixing RGBA colour keys.</summary>
    private const uint HashMultiplier = 0x9E3779B1;

    /// <summary>The uniform prefix that makes a SIMD run search worth starting.</summary>
    private const int RunPrefix = 4;

    /// <summary>The palette colours in first-occurrence order.</summary>
    private readonly Span<uint> _colours;

    /// <summary>The palette index plus one, with zero marking an empty slot.</summary>
    private readonly Span<ushort> _slots;

    /// <summary>Initializes a new instance of the <see cref="GifEncoderPalette"/> struct.</summary>
    /// <param name="colours">Space for the maximum GIF palette.</param>
    /// <param name="slots">The hash lookup scratch space.</param>
    internal GifEncoderPalette(Span<uint> colours, Span<ushort> slots)
    {
        _colours = colours;
        _slots = slots;
        _slots.Clear();
        TransparentIndex = -1;
    }

    /// <summary>Gets the number of occupied palette entries.</summary>
    internal int Count { readonly get; private set; }

    /// <summary>Gets the index of the transparent entry, or -1 if absent.</summary>
    internal int TransparentIndex { readonly get; private set; }

    /// <summary>Finds the palette index of a colour already seen when building the table.</summary>
    /// <param name="pixel">A little-endian straight-alpha RGBA8 word.</param>
    /// <param name="colours">The indexed colours.</param>
    /// <param name="slots">The colour hash lookup.</param>
    /// <returns>The colour index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte GetIndex(uint pixel, ReadOnlySpan<uint> colours, ReadOnlySpan<ushort> slots) =>
        (byte)(slots[FindSlot((pixel & AlphaMask) == 0 ? 0 : pixel, colours, slots)] - 1);

    /// <summary>Validates opacity and adds the colours in a packed image.</summary>
    /// <param name="pixels">The packed straight-alpha RGBA8 image.</param>
    /// <param name="width">The pixels per row.</param>
    /// <param name="token">Cancels palette construction between rows.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AddPixels(ReadOnlySpan<byte> pixels, int width, CancellationToken token) => IndexPixels(pixels, width, default, token);

    /// <summary>Builds the palette and, when scratch is supplied, records the indices at the same time.</summary>
    /// <param name="pixels">The packed straight-alpha RGBA8 image.</param>
    /// <param name="width">The pixels per row.</param>
    /// <param name="indices">The index buffer, or an empty span to build only the palette.</param>
    /// <param name="token">Cancels palette construction between rows.</param>
    internal void IndexPixels(ReadOnlySpan<byte> pixels, int width, Span<byte> indices, CancellationToken token)
    {
        var rgba = MemoryMarshal.Cast<byte, uint>(pixels);
        for (var offset = 0; offset < rgba.Length; offset += width)
        {
            token.ThrowIfCancellationRequested();
            IndexRow(rgba.Slice(offset, width), indices.IsEmpty ? default : indices.Slice(offset, width));
        }
    }

    /// <summary>Writes the unpadded RGB colour table.</summary>
    /// <param name="output">Space for three bytes per occupied entry.</param>
    internal readonly void WriteRgb(Span<byte> output)
    {
        for (var index = 0; index < Count; index++)
        {
            var colour = _colours[index];
            output[0] = (byte)colour;
            output[1] = (byte)(colour >> GreenShift);
            output[sizeof(ushort)] = (byte)(colour >> BlueShift);
            output = output[GifColours.EntryBytes..];
        }
    }

    /// <summary>Finds a colour's occupied slot or the next free slot.</summary>
    /// <param name="colour">The canonical RGBA key.</param>
    /// <param name="colours">The indexed colours.</param>
    /// <param name="slots">The colour hash lookup.</param>
    /// <returns>The slot for the key.</returns>
    private static int FindSlot(uint colour, ReadOnlySpan<uint> colours, ReadOnlySpan<ushort> slots)
    {
        var slot = (int)(unchecked(colour * HashMultiplier) >> HashShift);
        while (slots[slot] != 0 && colours[slots[slot] - 1] != colour)
        {
            slot = (slot + 1) & (Slots - 1);
        }

        return slot;
    }

    /// <summary>Skips long runs with the vectorized span search after a short scalar probe.</summary>
    /// <param name="row">The row starting at the current sample.</param>
    /// <param name="pixel">The first sample of the run.</param>
    /// <returns>The number of consecutive copies of the sample.</returns>
    private static int RunLength(ReadOnlySpan<uint> row, uint pixel)
    {
        if (row.Length < RunPrefix || row[1] != pixel || row[sizeof(ushort)] != pixel || row[RunPrefix - 1] != pixel)
        {
            return 1;
        }

        var changed = row[RunPrefix..].IndexOfAnyExcept(pixel);
        return changed < 0 ? row.Length : RunPrefix + changed;
    }

    /// <summary>Adds one palette entry per uniform run and writes all of its indices together.</summary>
    /// <param name="row">The packed RGBA samples.</param>
    /// <param name="indices">The matching index row, or empty to build only the palette.</param>
    private void IndexRow(ReadOnlySpan<uint> row, Span<byte> indices)
    {
        for (var offset = 0; offset < row.Length;)
        {
            var pixel = row[offset];
            var entry = Add(BitConverter.IsLittleEndian ? pixel : BinaryPrimitives.ReverseEndianness(pixel));
            var run = RunLength(row[offset..], pixel);
            if (!indices.IsEmpty)
            {
                if (run == 1)
                {
                    indices[offset] = entry;
                }
                else
                {
                    indices.Slice(offset, run).Fill(entry);
                }
            }

            offset += run;
        }
    }

    /// <summary>Validates a pixel and inserts its canonical colour when it is not present.</summary>
    /// <param name="pixel">A little-endian straight-alpha RGBA8 word.</param>
    /// <returns>The canonical palette entry for the sample.</returns>
    /// <exception cref="ArgumentException">The raster has fractional alpha or needs more than 256 palette entries.</exception>
    private byte Add(uint pixel)
    {
        var opacity = pixel & AlphaMask;
        if (opacity is not 0 and not AlphaMask)
        {
            throw new ArgumentException("GIF cannot represent fractional alpha.");
        }

        var colour = opacity == 0 ? 0 : pixel;
        var slot = FindSlot(colour, _colours, _slots);
        var entry = _slots[slot];
        if (entry != 0)
        {
            return (byte)(entry - 1);
        }

        if (Count == GifColours.MaxColours)
        {
            throw new ArgumentException("GIF needs at most 256 colours including transparency; quantize explicitly before encoding.");
        }

        if (opacity == 0)
        {
            TransparentIndex = Count;
        }

        _colours[Count] = colour;
        Count++;
        _slots[slot] = (ushort)Count;
        return (byte)(Count - 1);
    }
}
