// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Expands PNG samples into straight-alpha RGBA bytes.</summary>
internal static class PngPixelFormat
{
    /// <summary>The byte shifts within a packed RGBA pixel.</summary>
    private const int GreenShift = 8;

    /// <summary>The bit offset of the blue channel in RGBA.</summary>
    private const int BlueShift = 16;

    /// <summary>The bit offset of the alpha channel in RGBA.</summary>
    private const int AlphaShift = 24;

    /// <summary>The largest sample in a 16-bit channel.</summary>
    private const int WideMaximum = ushort.MaxValue;

    /// <summary>The width of an RGB triple.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>The offset of a blue channel.</summary>
    private const int Blue = 2;

    /// <summary>The position of the third sample in a 48-bit transparency key.</summary>
    private const int KeyBlueShift = 32;

    /// <summary>Repeats each grayscale sample in three colour channels.</summary>
    private static readonly Vector128<byte> GrayIndices = Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x01, 0x01, 0x01, 0xFF, 0x02, 0x02, 0x02, 0xFF, 0x03, 0x03, 0x03, 0xFF);

    /// <summary>Sets opacity without depending on the host's byte order.</summary>
    private static readonly Vector128<byte> OpaqueMask = Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Packs the palette once for the whole image.</summary>
    /// <param name="redGreenBlue">The palette triples in the file.</param>
    /// <param name="alpha">The optional palette entry alphas.</param>
    /// <param name="palette">Space for each packed palette entry.</param>
    internal static void BuildPalette(ReadOnlySpan<byte> redGreenBlue, ReadOnlySpan<byte> alpha, Span<uint> palette)
    {
        for (var index = 0; index < palette.Length; index++)
        {
            var entry = redGreenBlue[(index * RedGreenBlueBytes)..];
            var opacity = index < alpha.Length ? alpha[index] : byte.MaxValue;
            palette[index] = Pack(entry[0], entry[1], entry[Blue], opacity);
        }
    }

    /// <summary>Writes pass pixels to their positions in the output row.</summary>
    /// <param name="source">The reconstructed PNG scanline.</param>
    /// <param name="target">The output row starting at the first pass pixel.</param>
    /// <param name="format">The image sample layout.</param>
    /// <param name="palette">The packed palette entries.</param>
    /// <param name="key">The optional colour key in original sample precision.</param>
    /// <param name="width">The number of pixels in this pass.</param>
    /// <param name="step">The byte distance between output pixels.</param>
    internal static void Write(ReadOnlySpan<byte> source, Span<byte> target, PngHeader format, ReadOnlySpan<uint> palette, long key, int width, int step)
    {
        if (step == ImageSize.PixelBytes && format.Depth == PngHeader.ByteBits)
        {
            if (format.Color == PngHeader.RedGreenBlueAlpha)
            {
                source.CopyTo(target);
                return;
            }

            if (format.Color == PngHeader.RedGreenBlue && key == -1)
            {
                ExpandRedGreenBlue(source, target, Vector128.IsHardwareAccelerated);
                return;
            }

            if (format.Color == PngHeader.Gray && key == -1)
            {
                ExpandGray(source, target, Vector128.IsHardwareAccelerated);
                return;
            }
        }

        for (var x = 0; x < width; x++)
        {
            var pixel = Read(source, format, palette, key, x * format.Channels);
            BinaryPrimitives.WriteUInt32LittleEndian(target[(x * step)..], pixel);
        }
    }

    /// <summary>Expands a contiguous row of eight-bit RGB triples.</summary>
    /// <param name="source">The input RGB bytes.</param>
    /// <param name="target">The output RGBA bytes.</param>
    /// <param name="vectorize">Whether to use the vector loop.</param>
    internal static void ExpandRedGreenBlue(ReadOnlySpan<byte> source, Span<byte> target, bool vectorize)
    {
        if (vectorize)
        {
            while (source.Length >= Vector128<byte>.Count)
            {
                var redGreenBlue = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var redGreenBlueAlpha = RedGreenBlue24Vectors.ExpandFirst(redGreenBlue) | OpaqueMask;
                redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(target));
                source = source[RedGreenBlue24Vectors.GroupBytes..];
                target = target[Vector128<byte>.Count..];
            }
        }

        while (!source.IsEmpty)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target, Pack(source[0], source[1], source[Blue], byte.MaxValue));
            source = source[RedGreenBlueBytes..];
            target = target[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Expands a contiguous row of opaque eight-bit grayscale samples.</summary>
    /// <param name="source">The input grayscale bytes.</param>
    /// <param name="target">The output RGBA bytes.</param>
    /// <param name="vectorize">Whether to use the vector loop.</param>
    internal static void ExpandGray(ReadOnlySpan<byte> source, Span<byte> target, bool vectorize)
    {
        if (vectorize)
        {
            while (source.Length >= sizeof(uint))
            {
                var gray = Vector128.CreateScalar(MemoryMarshal.Read<uint>(source)).AsByte();
                var redGreenBlueAlpha = Vector128.Shuffle(gray, GrayIndices) | OpaqueMask;
                redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(target));
                source = source[sizeof(uint)..];
                target = target[Vector128<byte>.Count..];
            }
        }

        foreach (var gray in source)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target, Pack(gray, gray, gray, byte.MaxValue));
            target = target[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Reads an optional grayscale or RGB transparency key.</summary>
    /// <param name="alpha">The tRNS payload.</param>
    /// <param name="header">The sample layout.</param>
    /// <returns>The grayscale or packed RGB key, or -1 if absent.</returns>
    internal static long ColorKey(ReadOnlySpan<byte> alpha, PngHeader header)
    {
        if (alpha.IsEmpty || header.Color == PngHeader.Indexed)
        {
            return -1;
        }

        var red = BinaryPrimitives.ReadUInt16BigEndian(alpha);
        return header.Color == PngHeader.Gray
            ? red
            : PackKey(red, BinaryPrimitives.ReadUInt16BigEndian(alpha[sizeof(ushort)..]), BinaryPrimitives.ReadUInt16BigEndian(alpha[sizeof(uint)..]));
    }

    /// <summary>Gets a packed palette colour or rejects an undefined index.</summary>
    /// <param name="palette">The palette entries.</param>
    /// <param name="index">The pixel's palette index.</param>
    /// <returns>The packed palette colour.</returns>
    /// <exception cref="InvalidDataException">The index has no palette entry.</exception>
    internal static uint PalettePixel(ReadOnlySpan<uint> palette, int index) =>
        index < palette.Length ? palette[index] : throw InvalidPaletteIndex();

    /// <summary>Checks the indices of a reconstructed row without expanding it.</summary>
    /// <param name="row">The packed index samples.</param>
    /// <param name="paletteEntries">The number of valid entries, fewer than the depth can represent.</param>
    /// <param name="depth">The number of bits per index.</param>
    /// <param name="width">The number of indices, excluding packed padding.</param>
    internal static void ValidateIndices(ReadOnlySpan<byte> row, int paletteEntries, int depth, int width)
    {
        if (depth == PngHeader.ByteBits)
        {
            if (row.ContainsAnyInRange((byte)paletteEntries, byte.MaxValue))
            {
                throw InvalidPaletteIndex();
            }

            return;
        }

        for (var x = 0; x < width; x++)
        {
            if (PackedSample(row, depth, x) >= paletteEntries)
            {
                throw InvalidPaletteIndex();
            }
        }
    }

    /// <summary>Reads a sample at its original precision.</summary>
    /// <param name="source">The reconstructed scanline.</param>
    /// <param name="depth">The bits per sample.</param>
    /// <param name="index">The sample index.</param>
    /// <returns>The unsigned sample.</returns>
    internal static int Sample(ReadOnlySpan<byte> source, int depth, int index) =>
        depth switch
        {
            PngHeader.ByteBits => source[index],
            PngHeader.WideDepth => BinaryPrimitives.ReadUInt16BigEndian(source[(index * sizeof(ushort))..]),
            _ => PackedSample(source, depth, index),
        };

    /// <summary>Packs three original-precision samples for transparency comparison.</summary>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <returns>The packed key.</returns>
    internal static long PackKey(int red, int green, int blue) => (uint)red | ((long)green << PngHeader.WideDepth) | ((long)blue << KeyBlueShift);

    /// <summary>Reads one pixel before it is scattered into the output row.</summary>
    /// <param name="source">The scanline.</param>
    /// <param name="format">The sample layout.</param>
    /// <param name="palette">The packed palette.</param>
    /// <param name="key">The optional transparency key.</param>
    /// <param name="index">The first sample index.</param>
    /// <returns>A packed straight-alpha pixel.</returns>
    private static uint Read(ReadOnlySpan<byte> source, PngHeader format, ReadOnlySpan<uint> palette, long key, int index)
    {
        var first = Sample(source, format.Depth, index);
        return format.Color switch
        {
            PngHeader.Indexed => PalettePixel(palette, first),
            PngHeader.Gray => GrayPixel(first, format.Depth, first == key ? (byte)0 : byte.MaxValue),
            PngHeader.GrayAlpha => GrayPixel(first, format.Depth, Scale(Sample(source, format.Depth, index + 1), format.Depth)),
            _ => ColorPixel(source, format, first, index, key),
        };
    }

    /// <summary>Reads a truecolour pixel.</summary>
    /// <param name="source">The scanline.</param>
    /// <param name="format">The sample layout.</param>
    /// <param name="red">The red sample.</param>
    /// <param name="index">The first sample index.</param>
    /// <param name="key">The optional RGB transparency key.</param>
    /// <returns>A packed truecolour pixel.</returns>
    private static uint ColorPixel(ReadOnlySpan<byte> source, PngHeader format, int red, int index, long key)
    {
        var depth = format.Depth;
        var green = Sample(source, depth, index + 1);
        var blue = Sample(source, depth, index + Blue);
        var alpha = format.Color == PngHeader.RedGreenBlueAlpha
            ? Scale(Sample(source, depth, index + RedGreenBlueBytes), depth)
            : (byte)(PackKey(red, green, blue) == key ? 0 : byte.MaxValue);
        return Pack(Scale(red, depth), Scale(green, depth), Scale(blue, depth), alpha);
    }

    /// <summary>Reads an index or sample from the high-order bits first (§7.2).</summary>
    /// <param name="source">The packed scanline.</param>
    /// <param name="depth">The bits per sample, a divisor of eight.</param>
    /// <param name="index">The sample index.</param>
    /// <returns>The unsigned sample.</returns>
    private static int PackedSample(ReadOnlySpan<byte> source, int depth, int index)
    {
        var samplesPerByte = PngHeader.ByteBits / depth;
        var shift = PngHeader.ByteBits - depth - ((index % samplesPerByte) * depth);
        return (source[index / samplesPerByte] >> shift) & ((1 << depth) - 1);
    }

    /// <summary>Reports a pixel that refers to an undefined palette entry.</summary>
    /// <returns>The format error.</returns>
    private static InvalidDataException InvalidPaletteIndex() => new("PNG pixel refers to an undefined palette entry.");

    /// <summary>Scales a sample to eight bits using rounding.</summary>
    /// <param name="value">The original sample value.</param>
    /// <param name="depth">The original sample depth.</param>
    /// <returns>The eight-bit value.</returns>
    private static byte Scale(int value, int depth) => depth switch
    {
        PngHeader.ByteBits => (byte)value,
        PngHeader.WideDepth => (byte)(((value * byte.MaxValue) + (WideMaximum >> 1)) / WideMaximum),
        _ => (byte)(value * (byte.MaxValue / ((1 << depth) - 1))),
    };

    /// <summary>Packs a grayscale pixel and its alpha.</summary>
    /// <param name="value">The original grayscale sample.</param>
    /// <param name="depth">The original sample depth.</param>
    /// <param name="alpha">The eight-bit opacity.</param>
    /// <returns>The packed RGBA pixel.</returns>
    private static uint GrayPixel(int value, int depth, byte alpha)
    {
        var gray = Scale(value, depth);
        return Pack(gray, gray, gray, alpha);
    }

    /// <summary>Packs channels in RGBA byte order.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <param name="alpha">The opacity.</param>
    /// <returns>The packed RGBA pixel.</returns>
    private static uint Pack(byte red, byte green, byte blue, byte alpha) =>
        red | ((uint)green << GreenShift) | ((uint)blue << BlueShift) | ((uint)alpha << AlphaShift);
}
