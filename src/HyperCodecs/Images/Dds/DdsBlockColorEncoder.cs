// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Dds;

/// <summary>Fits the RGB565 endpoints and selects palette indices for BC1 through BC3.</summary>
internal static class DdsBlockColorEncoder
{
    /// <summary>Writes a BC colour plane using per-channel endpoint bounds.</summary>
    /// <param name="pixels">The 16 source RGBA pixels.</param>
    /// <param name="destination">The eight-byte colour plane.</param>
    /// <param name="format">The chosen BC format.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, Span<byte> destination, DdsBlockFormat format)
    {
        var bc1 = format == DdsBlockFormat.Bc1;
        var bounds = DdsColorEndpoints.Find(pixels, bc1);
        var transparent = bc1 && (byte)(bounds.Minimum >> DdsBlockColor.AlphaShift) < DdsColorEndpoints.AlphaThreshold;
        var minimum = DdsBlockColor.Quantize(bounds.Minimum);
        var maximum = DdsBlockColor.Quantize(bounds.Maximum);
        var first = transparent ? minimum : maximum;
        var second = transparent ? maximum : minimum;
        Span<uint> palette = stackalloc uint[DdsBlockColor.PaletteLength];
        DdsBlockColor.BuildPalette(first, second, format, palette);
        var usedColors = bc1 && first <= second ? DdsBlockColor.PaletteLength - 1 : DdsBlockColor.PaletteLength;
        var indices = BuildIndices(pixels, palette[..usedColors], transparent);
        BinaryPrimitives.WriteUInt16LittleEndian(destination, first);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[sizeof(ushort)..], second);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[sizeof(uint)..], indices);
    }

    /// <summary>Finds the closest available colour for each pixel and packs the selectors.</summary>
    /// <param name="pixels">The 16 source pixels.</param>
    /// <param name="palette">The opaque choices.</param>
    /// <param name="transparent">Whether the fourth choice is reserved for transparent pixels.</param>
    /// <returns>The little-endian sequence of two-bit indices.</returns>
    private static uint BuildIndices(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette, bool transparent)
    {
        uint indices = 0;
        for (var index = 0; index < DdsBlockDecoder.Pixels; index++)
        {
            var pixel = BinaryPrimitives.ReadUInt32LittleEndian(pixels[(index * ImageSize.PixelBytes)..]);
            var choice = transparent && (byte)(pixel >> DdsBlockColor.AlphaShift) < DdsColorEndpoints.AlphaThreshold
                ? DdsBlockColor.PaletteLength - 1
                : FindClosest(pixel, palette);
            indices |= (uint)choice << (index * DdsBlockDecoder.ColorIndexBits);
        }

        return indices;
    }

    /// <summary>Chooses the lowest squared RGB distance.</summary>
    /// <param name="pixel">The source colour.</param>
    /// <param name="palette">The candidate colours.</param>
    /// <returns>The selected candidate index.</returns>
    private static int FindClosest(uint pixel, ReadOnlySpan<uint> palette)
    {
        var closest = 0;
        var best = int.MaxValue;
        for (var index = 0; index < palette.Length; index++)
        {
            var sample = palette[index];
            var red = (byte)pixel - (byte)sample;
            var green = (byte)(pixel >> DdsBlockColor.GreenShift) - (byte)(sample >> DdsBlockColor.GreenShift);
            var blue = (byte)(pixel >> DdsBlockColor.BlueShift) - (byte)(sample >> DdsBlockColor.BlueShift);
            var distance = (red * red) + (green * green) + (blue * blue);
            if (distance >= best)
            {
                continue;
            }

            best = distance;
            closest = index;
        }

        return closest;
    }
}
