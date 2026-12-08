// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Dds;

/// <summary>Converts and interpolates the RGB565 colour endpoints shared by BC1 through BC3.</summary>
internal static class DdsBlockColor
{
    /// <summary>The number of bits in one byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The green byte offset in a packed RGBA word, expressed in bits.</summary>
    internal const int GreenShift = ByteBits;

    /// <summary>The blue byte offset in a packed RGBA word, expressed in bits.</summary>
    internal const int BlueShift = ByteBits + ByteBits;

    /// <summary>The alpha byte offset in a packed RGBA word, expressed in bits.</summary>
    internal const int AlphaShift = BlueShift + ByteBits;

    /// <summary>The alpha bits of an opaque pixel.</summary>
    internal const uint Opaque = 0xFF000000;

    /// <summary>The number of entries in the BC colour palette.</summary>
    internal const int PaletteLength = 4;

    /// <summary>The 5-bit red and blue sample mask.</summary>
    private const uint Mask5 = 0x1F;

    /// <summary>The 6-bit green sample mask.</summary>
    private const uint Mask6 = 0x3F;

    /// <summary>The green bit offset in RGB565.</summary>
    private const int Green565Shift = 5;

    /// <summary>The red bit offset in RGB565.</summary>
    private const int Red565Shift = 11;

    /// <summary>The shift used to expand 5 bits to the high bits of a byte.</summary>
    private const int Expand5 = 3;

    /// <summary>The shift used to expand 6 bits to the high bits of a byte.</summary>
    private const int Expand6 = 2;

    /// <summary>The index of the first interpolated colour.</summary>
    private const int FirstInterpolated = 2;

    /// <summary>The index of the second interpolated colour or transparent entry.</summary>
    private const int LastColor = 3;

    /// <summary>Builds the four values described in Microsoft's DDS block compression guide, BC1 through BC3.</summary>
    /// <param name="first">The first encoded RGB565 endpoint.</param>
    /// <param name="second">The second encoded RGB565 endpoint.</param>
    /// <param name="format">The block colour interpretation.</param>
    /// <param name="palette">The four packed RGBA words.</param>
    internal static void BuildPalette(ushort first, ushort second, DdsBlockFormat format, Span<uint> palette)
    {
        var color0 = Expand(first);
        var color1 = Expand(second);
        palette[0] = color0;
        palette[1] = color1;
        if (first > second || format is DdsBlockFormat.Bc2 or DdsBlockFormat.Bc3)
        {
            palette[FirstInterpolated] = (Opaque | BlendTwoToOne(color0, color1));
            palette[LastColor] = (Opaque | BlendTwoToOne(color1, color0));
        }
        else
        {
            palette[FirstInterpolated] = Opaque | BlendEqual(color0, color1);
            palette[LastColor] = format == DdsBlockFormat.Bc1RedGreenBlue ? Opaque : 0;
        }
    }

    /// <summary>Rounds an RGBA8 colour to its RGB565 endpoint.</summary>
    /// <param name="color">The packed RGBA colour.</param>
    /// <returns>The nearest 5:6:5 sample.</returns>
    internal static ushort Quantize(uint color)
    {
        const uint rounding = byte.MaxValue / 2;
        var red = (((byte)color * Mask5) + rounding) / byte.MaxValue;
        var green = (((byte)(color >> GreenShift) * Mask6) + rounding) / byte.MaxValue;
        var blue = (((byte)(color >> BlueShift) * Mask5) + rounding) / byte.MaxValue;
        return (ushort)((red << Red565Shift) | (green << Green565Shift) | blue);
    }

    /// <summary>Expands an RGB565 endpoint to an opaque RGBA8 word.</summary>
    /// <param name="packed">The RGB565 sample.</param>
    /// <returns>The widened colour with red in the low byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Expand(uint packed)
    {
        var red = (packed >> Red565Shift) & Mask5;
        var green = (packed >> Green565Shift) & Mask6;
        var blue = packed & Mask5;
        red = (red << Expand5) | (red >> Expand6);
        green = (green << Expand6) | (green >> (Expand6 + Expand6));
        blue = (blue << Expand5) | (blue >> Expand6);
        return Opaque | red | (green << GreenShift) | (blue << BlueShift);
    }

    /// <summary>Interpolates RGB at a two-to-one weight.</summary>
    /// <param name="first">The endpoint weighted twice.</param>
    /// <param name="second">The endpoint weighted once.</param>
    /// <returns>The blended RGB channels without alpha.</returns>
    private static uint BlendTwoToOne(uint first, uint second)
    {
        const uint two = 2;
        const uint denominator = 3;
        var red = (((byte)first * two) + (byte)second) / denominator;
        var green = (((byte)(first >> GreenShift) * two) + (byte)(second >> GreenShift)) / denominator;
        var blue = (((byte)(first >> BlueShift) * two) + (byte)(second >> BlueShift)) / denominator;
        return red | (green << GreenShift) | (blue << BlueShift);
    }

    /// <summary>Interpolates RGB at equal weights.</summary>
    /// <param name="first">The first endpoint.</param>
    /// <param name="second">The second endpoint.</param>
    /// <returns>The midpoint RGB channels without alpha.</returns>
    private static uint BlendEqual(uint first, uint second)
    {
        const uint half = 2;
        var red = ((byte)first + (uint)(byte)second) / half;
        var green = ((byte)(first >> GreenShift) + (uint)(byte)(second >> GreenShift)) / half;
        var blue = ((byte)(first >> BlueShift) + (uint)(byte)(second >> BlueShift)) / half;
        return red | (green << GreenShift) | (blue << BlueShift);
    }
}
