// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>
/// Makes the colours controls take, which are 0xAARRGGBB, from the numbers other code and design tools use, and reads them back.
/// Red, green, blue, alpha, saturation, value and lightness go from 0 to 1, and a hue is in degrees. A number outside its range is kept
/// within it, and one that is not a number is 0.
/// </summary>
public static class Argb
{
    /// <summary>The largest value of one channel.</summary>
    private const float ChannelMax = 255;

    /// <summary>The bits to move alpha up to its place in a colour.</summary>
    private const int AlphaShift = 24;

    /// <summary>The bits to move red up to its place in a colour.</summary>
    private const int RedShift = 16;

    /// <summary>The bits to move green up to its place in a colour.</summary>
    private const int GreenShift = 8;

    /// <summary>Gets the opaque colour for red, green and blue.</summary>
    /// <param name="red">Red, from 0 to 1.</param>
    /// <param name="green">Green, from 0 to 1.</param>
    /// <param name="blue">Blue, from 0 to 1.</param>
    /// <returns>The colour as 0xAARRGGBB with full alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FromRgb(float red, float green, float blue) => FromRgba(red, green, blue, 1);

    /// <summary>Gets the opaque colour for red, green and blue.</summary>
    /// <param name="color">Red, green and blue as X, Y and Z, from 0 to 1.</param>
    /// <returns>The colour as 0xAARRGGBB with full alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FromRgb(Vector3 color) => FromRgba(color.X, color.Y, color.Z, 1);

    /// <summary>Gets the colour for red, green, blue and alpha. Alpha is kept apart, so the channels are not multiplied by it.</summary>
    /// <param name="red">Red, from 0 to 1.</param>
    /// <param name="green">Green, from 0 to 1.</param>
    /// <param name="blue">Blue, from 0 to 1.</param>
    /// <param name="alpha">Alpha, from 0 for clear to 1 for solid.</param>
    /// <returns>The colour as 0xAARRGGBB.</returns>
    public static uint FromRgba(float red, float green, float blue, float alpha) =>
        (Channel(alpha) << AlphaShift) | (Channel(red) << RedShift) | (Channel(green) << GreenShift) | Channel(blue);

    /// <summary>Gets the colour for red, green, blue and alpha.</summary>
    /// <param name="color">Red, green, blue and alpha as X, Y, Z and W, from 0 to 1.</param>
    /// <returns>The colour as 0xAARRGGBB.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FromRgba(Vector4 color) => FromRgba(color.X, color.Y, color.Z, color.W);

    /// <summary>Gets the colour for red, green, blue and alpha that are whole numbers already.</summary>
    /// <param name="red">Red, from 0 to 255.</param>
    /// <param name="green">Green, from 0 to 255.</param>
    /// <param name="blue">Blue, from 0 to 255.</param>
    /// <param name="alpha">Alpha, from 0 for clear to 255 for solid.</param>
    /// <returns>The colour as 0xAARRGGBB.</returns>
    public static uint FromBytes(byte red, byte green, byte blue, byte alpha) =>
        ((uint)alpha << AlphaShift) | ((uint)red << RedShift) | ((uint)green << GreenShift) | blue;

    /// <summary>Gets the opaque colour for a hue, saturation and value, which some tools call HSB.</summary>
    /// <param name="hue">The hue in degrees; a whole turn is 360, and more or less goes round again.</param>
    /// <param name="saturation">The saturation, from 0 to 1.</param>
    /// <param name="value">The value, or brightness, from 0 to 1.</param>
    /// <returns>The colour as 0xAARRGGBB with full alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FromHsv(float hue, float saturation, float value) => HsvColors.ToRgb(new(hue, saturation, value));

    /// <summary>Gets the colour for a hue, saturation, value and alpha.</summary>
    /// <param name="hue">The hue in degrees.</param>
    /// <param name="saturation">The saturation, from 0 to 1.</param>
    /// <param name="value">The value, or brightness, from 0 to 1.</param>
    /// <param name="alpha">Alpha, from 0 for clear to 1 for solid.</param>
    /// <returns>The colour as 0xAARRGGBB.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FromHsva(float hue, float saturation, float value, float alpha) =>
        HsvColors.ToArgb(new(hue, saturation, value), (int)Channel(alpha));

    /// <summary>Gets the opaque colour for a hue, saturation and lightness, as CSS writes colours.</summary>
    /// <param name="hue">The hue in degrees.</param>
    /// <param name="saturation">The saturation, from 0 to 1.</param>
    /// <param name="lightness">The lightness, from 0 for black to 1 for white.</param>
    /// <returns>The colour as 0xAARRGGBB with full alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FromHsl(float hue, float saturation, float lightness) => HslColors.ToRgb(new(hue, saturation, lightness));

    /// <summary>Gets the colour for a hue, saturation, lightness and alpha.</summary>
    /// <param name="hue">The hue in degrees.</param>
    /// <param name="saturation">The saturation, from 0 to 1.</param>
    /// <param name="lightness">The lightness, from 0 for black to 1 for white.</param>
    /// <param name="alpha">Alpha, from 0 for clear to 1 for solid.</param>
    /// <returns>The colour as 0xAARRGGBB.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FromHsla(float hue, float saturation, float lightness, float alpha) =>
        HsvColors.ToArgb(HslColors.ToHsv(new(hue, saturation, lightness)), (int)Channel(alpha));

    /// <summary>Reads a colour's red, green, blue and alpha.</summary>
    /// <param name="argb">The colour as 0xAARRGGBB.</param>
    /// <returns>Red, green, blue and alpha as X, Y, Z and W, from 0 to 1.</returns>
    public static Vector4 ToRgba(uint argb) =>
        new Vector4((byte)(argb >> RedShift), (byte)(argb >> GreenShift), (byte)argb, argb >> AlphaShift) / ChannelMax;

    /// <summary>Reads a colour's hue, saturation and value. A grey has no hue, and gets 0.</summary>
    /// <param name="argb">The colour as 0xAARRGGBB; its alpha is not read.</param>
    /// <returns>The hue, saturation and value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static HsvColor ToHsv(uint argb) => HsvColors.FromArgb(argb, 0);

    /// <summary>Reads a colour's hue, saturation and lightness. A grey has no hue, and gets 0.</summary>
    /// <param name="argb">The colour as 0xAARRGGBB; its alpha is not read.</param>
    /// <returns>The hue, saturation and lightness.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static HslColor ToHsl(uint argb) => HslColors.FromHsv(ToHsv(argb));

    /// <summary>Turns a channel from 0 to 1 into 0 to 255, to the nearest.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The channel.</returns>
    private static uint Channel(float level) => (uint)MathF.Round(float.Clamp(float.IsNaN(level) ? 0 : level, 0, 1) * ChannelMax, MidpointRounding.AwayFromZero);
}
