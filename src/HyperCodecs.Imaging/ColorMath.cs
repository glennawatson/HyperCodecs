// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>Mixes colours and measures their contrast, as KDE's colour utilities do for the shades a style derives from a scheme.</summary>
public static class ColorMath
{
    /// <summary>The alpha of an opaque colour.</summary>
    public static readonly uint Opaque = 0xFF000000;

    /// <summary>The colour channels of a colour.</summary>
    public static readonly uint ColorMask = 0x00FFFFFF;

    /// <summary>The bits a channel is shifted by for red.</summary>
    private const int RedShift = 16;

    /// <summary>The bits a channel is shifted by for green.</summary>
    private const int GreenShift = 8;

    /// <summary>The bits a channel is shifted by for alpha.</summary>
    private const int AlphaShift = 24;

    /// <summary>The largest channel value.</summary>
    private const double ChannelMax = 255;

    /// <summary>The mask of one channel.</summary>
    private const uint ChannelMask = 0xFF;

    /// <summary>The sRGB value under which a channel is linear.</summary>
    private const double LinearLimit = 0.03928;

    /// <summary>The slope of the linear part of the sRGB curve.</summary>
    private const double LinearSlope = 12.92;

    /// <summary>The offset of the curved part of the sRGB curve.</summary>
    private const double CurveOffset = 0.055;

    /// <summary>The scale of the curved part of the sRGB curve.</summary>
    private const double CurveScale = 1.055;

    /// <summary>The exponent of the curved part of the sRGB curve.</summary>
    private const double CurveExponent = 2.4;

    /// <summary>The weight of red in luminance.</summary>
    private const double RedWeight = 0.2126;

    /// <summary>The weight of green in luminance.</summary>
    private const double GreenWeight = 0.7152;

    /// <summary>The weight of blue in luminance.</summary>
    private const double BlueWeight = 0.0722;

    /// <summary>The flare added to both sides of a contrast ratio.</summary>
    private const double Flare = 0.05;

    /// <summary>Mixes two colours, alpha included.</summary>
    /// <param name="from">The colour at an amount of 0.</param>
    /// <param name="to">The colour at an amount of 1.</param>
    /// <param name="amount">How far towards <paramref name="to"/>, from 0 to 1.</param>
    /// <returns>The mixed colour as 0xAARRGGBB.</returns>
    public static uint Mix(uint from, uint to, double amount)
    {
        var t = Math.Clamp(amount, 0, 1);
        return (Channel(from, to, AlphaShift, t) << AlphaShift)
            | (Channel(from, to, RedShift, t) << RedShift)
            | (Channel(from, to, GreenShift, t) << GreenShift)
            | Channel(from, to, 0, t);
    }

    /// <summary>Gives a colour a new alpha.</summary>
    /// <param name="argb">The colour.</param>
    /// <param name="alpha">The alpha, from 0 to 1.</param>
    /// <returns>The colour with that alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint WithAlpha(uint argb, double alpha) =>
        ((uint)Math.Round(Math.Clamp(alpha, 0, 1) * ChannelMax) << AlphaShift) | (argb & ColorMask);

    /// <summary>Makes a colour opaque.</summary>
    /// <param name="argb">The colour.</param>
    /// <returns>The colour with full alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Solid(uint argb) => Opaque | (argb & ColorMask);

    /// <summary>Gets the alpha of a colour.</summary>
    /// <param name="argb">The colour.</param>
    /// <returns>The alpha, from 0 to 255.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint AlphaOf(uint argb) => argb >> AlphaShift;

    /// <summary>Gets the relative luminance of a colour, ignoring its alpha.</summary>
    /// <param name="argb">The colour.</param>
    /// <returns>The luminance, from 0 to 1.</returns>
    public static double Luminance(uint argb) =>
        (RedWeight * Linear((argb >> RedShift) & ChannelMask))
        + (GreenWeight * Linear((argb >> GreenShift) & ChannelMask))
        + (BlueWeight * Linear(argb & ChannelMask));

    /// <summary>Gets the contrast ratio of two colours, from 1 to 21.</summary>
    /// <param name="first">One colour.</param>
    /// <param name="second">The other colour.</param>
    /// <returns>The ratio.</returns>
    public static double Contrast(uint first, uint second)
    {
        var a = Luminance(first) + Flare;
        var b = Luminance(second) + Flare;
        return a > b ? a / b : b / a;
    }

    /// <summary>Picks the colour that reads best on a background: <paramref name="preferred"/> when it reaches the ratio, else black or white.</summary>
    /// <param name="preferred">The colour wanted.</param>
    /// <param name="background">The background it stands on.</param>
    /// <param name="ratio">The contrast needed.</param>
    /// <returns>The readable colour.</returns>
    public static uint Readable(uint preferred, uint background, double ratio)
    {
        if (Contrast(preferred, background) >= ratio)
        {
            return preferred;
        }

        return Contrast(Opaque, background) >= Contrast(uint.MaxValue, background) ? Opaque : uint.MaxValue;
    }

    /// <summary>Mixes one channel.</summary>
    /// <param name="from">The first colour.</param>
    /// <param name="to">The second colour.</param>
    /// <param name="shift">The channel's shift.</param>
    /// <param name="amount">The amount, from 0 to 1.</param>
    /// <returns>The channel value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Channel(uint from, uint to, int shift, double amount)
    {
        var a = (from >> shift) & ChannelMask;
        return (uint)Math.Round(a + ((((to >> shift) & ChannelMask) - (double)a) * amount));
    }

    /// <summary>Turns an sRGB channel into linear light.</summary>
    /// <param name="channel">The channel, from 0 to 255.</param>
    /// <returns>The linear value, from 0 to 1.</returns>
    private static double Linear(uint channel)
    {
        var c = channel / ChannelMax;
        return c <= LinearLimit ? c / LinearSlope : Math.Pow((c + CurveOffset) / CurveScale, CurveExponent);
    }
}
