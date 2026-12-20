// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>Turns hue, saturation and lightness into hue, saturation and value and back; the hue is the same in both.</summary>
public static class HslColors
{
    /// <summary>The number of halves in a whole.</summary>
    private const float Two = 2;

    /// <summary>Gets a colour's lightness form from its value form.</summary>
    /// <param name="color">The hue, saturation and value; numbers outside their ranges are kept within them.</param>
    /// <returns>The hue, saturation and lightness of the same colour.</returns>
    public static HslColor FromHsv(HsvColor color)
    {
        var saturation = Clamp(color.Saturation);
        var value = Clamp(color.Value);
        var lightness = value * (1 - (saturation / Two));
        var room = Math.Min(lightness, 1 - lightness);
        return new(color.Hue, room > 0 ? (value - lightness) / room : 0, lightness);
    }

    /// <summary>Gets a colour's value form from its lightness form.</summary>
    /// <param name="color">The hue, saturation and lightness; numbers outside their ranges are kept within them.</param>
    /// <returns>The hue, saturation and value of the same colour.</returns>
    public static HsvColor ToHsv(HslColor color)
    {
        var saturation = Clamp(color.Saturation);
        var lightness = Clamp(color.Lightness);
        var value = lightness + (saturation * Math.Min(lightness, 1 - lightness));
        return new(color.Hue, value > 0 ? Two * (1 - (lightness / value)) : 0, value);
    }

    /// <summary>Gets the opaque colour for a hue, saturation and lightness.</summary>
    /// <param name="color">The hue, saturation and lightness.</param>
    /// <returns>The colour as ARGB with full alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint ToRgb(HslColor color) => HsvColors.ToRgb(ToHsv(color));

    /// <summary>Keeps a share within 0 to 1, and one that is not a number at 0.</summary>
    /// <param name="share">The share.</param>
    /// <returns>The share kept within range.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Clamp(float share) => Math.Clamp(float.IsNaN(share) ? 0 : share, 0, 1);
}
