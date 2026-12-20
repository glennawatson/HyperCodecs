// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>Turns colours into hue, saturation and value and back, for the colour chooser.</summary>
public static class HsvColors
{
    /// <summary>The degrees in a full turn of the hue.</summary>
    private const float FullTurn = 360;

    /// <summary>The degrees of hue between one corner of the colour hexagon and the next.</summary>
    private const float SectorSize = 60;

    /// <summary>The largest value of one channel.</summary>
    private const float ChannelMax = 255;

    /// <summary>Added to a channel before it is cut to a whole number, so that it rounds.</summary>
    private const float Rounding = 0.5F;

    /// <summary>The bits to move red up to its place in a colour.</summary>
    private const int RedShift = 16;

    /// <summary>The bits to move green up to its place in a colour.</summary>
    private const int GreenShift = 8;

    /// <summary>The bits to move alpha up to its place in a colour.</summary>
    private const int AlphaShift = 24;

    /// <summary>The bits of one channel.</summary>
    private const uint ChannelMask = 0xFF;

    /// <summary>The bits of a colour that hold red, green and blue.</summary>
    private const uint ColorBits = 0x00FFFFFF;

    /// <summary>The sector of the hexagon that has green rising from the red corner.</summary>
    private const int RedToYellow = 0;

    /// <summary>The sector of the hexagon that has red falling away from the yellow corner.</summary>
    private const int YellowToGreen = 1;

    /// <summary>The sector of the hexagon that has blue rising from the green corner.</summary>
    private const int GreenToCyan = 2;

    /// <summary>The sector of the hexagon that has green falling away from the cyan corner.</summary>
    private const int CyanToBlue = 3;

    /// <summary>The sector of the hexagon that has red rising from the blue corner.</summary>
    private const int BlueToMagenta = 4;

    /// <summary>Gets the opaque colour for a hue, saturation and value.</summary>
    /// <param name="color">The hue, saturation and value; a value outside its range is kept within it, and a hue that is not a number is red.</param>
    /// <returns>The colour as ARGB with full alpha.</returns>
    public static uint ToRgb(HsvColor color)
    {
        var saturation = Math.Clamp(float.IsNaN(color.Saturation) ? 0 : color.Saturation, 0, 1);
        var value = Math.Clamp(float.IsNaN(color.Value) ? 0 : color.Value, 0, 1);
        var hue = float.IsFinite(color.Hue) ? color.Hue % FullTurn : 0;
        hue = hue < 0 ? hue + FullTurn : hue;

        // A hue just below zero adds up to a whole turn once rounded, which is red again, not a sixth sector.
        hue = hue >= FullTurn ? 0 : hue;
        var position = hue / SectorSize;
        var sector = (int)position;
        var fraction = position - sector;
        var low = value * (1 - saturation);
        var falling = value * (1 - (saturation * fraction));
        var rising = value * (1 - (saturation * (1 - fraction)));
        return sector switch
        {
            RedToYellow => Pack(value, rising, low),
            YellowToGreen => Pack(falling, value, low),
            GreenToCyan => Pack(low, value, rising),
            CyanToBlue => Pack(low, falling, value),
            BlueToMagenta => Pack(rising, low, value),
            _ => Pack(value, low, falling),
        };
    }

    /// <summary>Gets the colour for a hue, saturation and value with an alpha.</summary>
    /// <param name="color">The hue, saturation and value.</param>
    /// <param name="alpha">The alpha, from 0 to 255; one outside that is kept within it.</param>
    /// <returns>The colour as ARGB.</returns>
    public static uint ToArgb(HsvColor color, int alpha) => ((uint)Math.Clamp(alpha, 0, (int)ChannelMax) << AlphaShift) | (ToRgb(color) & ColorBits);

    /// <summary>Reads a colour's hue, saturation and value.</summary>
    /// <param name="argb">The colour as ARGB; its alpha is not read.</param>
    /// <param name="greyHue">The hue to give a colour with none, which is a grey: its red, green and blue are the same, so it has no hue.</param>
    /// <returns>The hue, saturation and value.</returns>
    public static HsvColor FromArgb(uint argb, float greyHue)
    {
        var red = (int)((argb >> RedShift) & ChannelMask);
        var green = (int)((argb >> GreenShift) & ChannelMask);
        var blue = (int)(argb & ChannelMask);
        var most = Math.Max(red, Math.Max(green, blue));
        var spread = most - Math.Min(red, Math.Min(green, blue));
        var saturation = most == 0 ? 0 : spread / (float)most;
        var value = most / ChannelMax;
        if (spread == 0)
        {
            return new(greyHue, saturation, value);
        }

        var hue = SectorOf(red, green, blue, most, spread) * SectorSize;
        return new(hue < 0 ? hue + FullTurn : hue, saturation, value);
    }

    /// <summary>Gets the colour at the full saturation and value of a hue.</summary>
    /// <param name="hue">The hue in degrees.</param>
    /// <returns>The colour as ARGB with full alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint ToPure(float hue) => ToRgb(new(hue, 1, 1));

    /// <summary>Gets where a colour is round the hexagon, counted in sectors from red; a negative number is just short of red from the other side.</summary>
    /// <param name="red">Red, from 0 to 255.</param>
    /// <param name="green">Green.</param>
    /// <param name="blue">Blue.</param>
    /// <param name="most">The largest of the three.</param>
    /// <param name="spread">The largest less the least, which is not 0.</param>
    /// <returns>The place.</returns>
    private static float SectorOf(int red, int green, int blue, int most, int spread)
    {
        if (most == red)
        {
            return (green - blue) / (float)spread;
        }

        return most == green ? ((blue - red) / (float)spread) + GreenToCyan : ((red - green) / (float)spread) + BlueToMagenta;
    }

    /// <summary>Packs three channels of 0 to 1 into an opaque colour.</summary>
    /// <param name="red">Red.</param>
    /// <param name="green">Green.</param>
    /// <param name="blue">Blue.</param>
    /// <returns>The colour.</returns>
    private static uint Pack(float red, float green, float blue) =>
        ColorMath.Opaque | (Channel(red) << RedShift) | (Channel(green) << GreenShift) | Channel(blue);

    /// <summary>Turns a channel from 0 to 1 into 0 to 255.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The channel.</returns>
    private static uint Channel(float level) => (uint)((level * ChannelMax) + Rounding);
}
