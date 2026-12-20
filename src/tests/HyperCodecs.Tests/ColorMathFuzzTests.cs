// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Gives the colour arithmetic and the colour conversions generated colours, amounts and angles.</summary>
public sealed class ColorMathFuzzTests
{
    /// <summary>The bits below a colour's alpha.</summary>
    private const int AlphaShift = 24;

    /// <summary>The bits below a colour's red.</summary>
    private const int RedShift = 16;

    /// <summary>The bits below a colour's green.</summary>
    private const int GreenShift = 8;

    /// <summary>The mask of one channel.</summary>
    private const uint ChannelMask = 0xFF;

    /// <summary>The largest value of a channel.</summary>
    private const double ChannelMax = 255;

    /// <summary>The most a channel may be off after a trip through another colour model.</summary>
    private const int ChannelSlack = 1;

    /// <summary>The most a floating point result may be off.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The greatest contrast ratio two colours can have.</summary>
    private const double MostContrast = 21;

    /// <summary>The contrast ratio the readable colour is asked for.</summary>
    private const double AskedContrast = 4.5;

    /// <summary>A contrast ratio no two colours reach, so only black or white can be readable on it.</summary>
    private const double UnreachableContrast = 100;

    /// <summary>The most turns of the colour wheel a hue is given.</summary>
    private const int MostTurns = 3;

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 2_000;

    /// <summary>How often a realistic choice is made, against <see cref="Rare"/>.</summary>
    private const int Common = 8;

    /// <summary>How often an edge is chosen.</summary>
    private const int Rare = 1;

    /// <summary>The degrees of a full turn.</summary>
    private const float FullTurn = 360;

    /// <summary>Gets any colour, with its alpha, as the colours of a layout are written.</summary>
    private static Gen<uint> Colors => Gen.Frequency(
        (Common, Gen.UInt),
        (Rare, Gen.OneOf(0U, uint.MaxValue, ColorMath.Opaque, ColorMath.ColorMask, 0xFF000001U)));

    /// <summary>Gets amounts from before nothing to past everything, with the edges and infinities now and then.</summary>
    private static Gen<double> Amounts => Gen.Frequency(
        (Common, Gen.Double[-0.5, 1.5]),
        (Rare, Gen.OneOf(0D, 1D, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, double.MinValue)));

    /// <summary>Gets angles of any size, with the sign, the turn, and NaN and infinity now and then.</summary>
    private static Gen<float> Hues => Gen.Frequency(
        (Common, Gen.Float[-1000, 1000]),
        (Rare, Gen.OneOf(float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0F, FullTurn, -FullTurn, float.MaxValue)));

    /// <summary>Gets alphas on both sides of their range, with the extremes now and then.</summary>
    private static Gen<int> Alphas => Gen.Frequency(
        (Common, Gen.Int[-1, (int)ChannelMax + 1]),
        (Rare, Gen.OneOf(int.MinValue, int.MaxValue)));

    /// <summary>Gets fractions of a colour channel, with the edges and NaN now and then.</summary>
    private static Gen<float> Levels => Gen.Frequency(
        (Common, Gen.Float[-0.5F, 1.5F]),
        (Rare, Gen.OneOf(float.NaN, 0F, 1F, float.PositiveInfinity, float.NegativeInfinity)));

    /// <summary>Verifies a mix keeps every channel between the two colours' channels, equals each end at its end, and never moves the wrong way.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyMix_StaysBetweenItsEnds()
    {
        var checkedCases = 0;
        Gen.Select(Colors, Colors, Amounts).Sample(
            (from, to, amount) =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var mixed = ColorMath.Mix(from, to, amount);
                var clamped = Math.Clamp(amount, 0, 1);
                var inside = true;
                for (var shift = 0; shift <= AlphaShift; shift += GreenShift)
                {
                    var a = (int)((from >> shift) & ChannelMask);
                    var b = (int)((to >> shift) & ChannelMask);
                    var m = (int)((mixed >> shift) & ChannelMask);
                    inside &= m >= Math.Min(a, b) && m <= Math.Max(a, b);
                }

                return inside
                    && ColorMath.Mix(from, to, 0) == from
                    && ColorMath.Mix(from, to, 1) == to
                    && ColorMath.Mix(from, from, amount) == from
                    && ColorMath.Mix(from, to, clamped) == mixed;
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Verifies alpha helpers: a new alpha is the amount rounded to a byte and keeps the colour, solid keeps the colour and fills the alpha, and the alpha reads back.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyAlpha_IsSetAndReadBack()
    {
        var checkedCases = 0;
        Gen.Select(Colors, Amounts).Sample(
            (color, alpha) =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var expectedAlpha = (uint)Math.Round(Math.Clamp(alpha, 0, 1) * ChannelMax);
                var faded = ColorMath.WithAlpha(color, alpha);
                var solid = ColorMath.Solid(color);
                return ColorMath.AlphaOf(faded) == expectedAlpha
                    && (faded & ColorMath.ColorMask) == (color & ColorMath.ColorMask)
                    && ColorMath.AlphaOf(solid) == ChannelMask
                    && (solid & ColorMath.ColorMask) == (color & ColorMath.ColorMask)
                    && ColorMath.AlphaOf(color) == color >> AlphaShift
                    && ColorMath.Solid(solid) == solid;
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Verifies luminance is between 0 and 1 and ignores alpha, and a brighter grey is never darker.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyColor_HasALuminanceBetweenZeroAndOneThatIgnoresAlpha()
    {
        var checkedCases = 0;
        Gen.Select(Colors, Colors, Gen.Byte, Gen.Byte).Sample(
            (color, other, darker, brighter) =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var luminance = ColorMath.Luminance(color);
                var low = Math.Min(darker, brighter);
                var high = Math.Max(darker, brighter);
                return luminance is >= 0 and <= 1 + Tolerance
                    && Math.Abs(ColorMath.Luminance(color) - ColorMath.Luminance((other & ~ColorMath.ColorMask) | (color & ColorMath.ColorMask))) < Tolerance
                    && ColorMath.Luminance(Grey(low)) <= ColorMath.Luminance(Grey(high));
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Verifies the contrast of two colours is from 1 to 21, the same either way round, and 1 for a colour with itself.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyTwoColors_HaveAContrastFromOneToTwentyOne()
    {
        var checkedCases = 0;
        Gen.Select(Colors, Colors).Sample(
            (left, right) =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var ratio = ColorMath.Contrast(left, right);
                var reversed = ColorMath.Contrast(right, left);
                return ratio >= 1
                    && ratio <= MostContrast + Tolerance
                    && Math.Abs(ratio - reversed) < Tolerance
                    && Math.Abs(ColorMath.Contrast(left, left) - 1) < Tolerance
                    && ratio <= ColorMath.Contrast(ColorMath.Opaque, uint.MaxValue) + Tolerance;
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Verifies the readable colour is the preferred one when it reaches the ratio, else the black or white that stands out more.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyBackground_GetsAReadableColor()
    {
        var checkedCases = 0;
        Gen.Select(Colors, Colors, Gen.OneOf(1D, AskedContrast, MostContrast, UnreachableContrast)).Sample(
            (preferred, background, ratio) =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var readable = ColorMath.Readable(preferred, background, ratio);
                var againstBlack = ColorMath.Contrast(ColorMath.Opaque, background);
                var againstWhite = ColorMath.Contrast(uint.MaxValue, background);
                if (ColorMath.Contrast(preferred, background) >= ratio)
                {
                    return readable == preferred;
                }

                return readable == (againstBlack >= againstWhite ? ColorMath.Opaque : uint.MaxValue);
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Verifies a colour read into hue, saturation and value and turned back is the same colour, to within a step of each channel, and greys keep the grey hue given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyColor_SurvivesATripThroughHsv()
    {
        var checkedCases = 0;
        Gen.Select(Colors, Hues).Sample(
            (color, greyHue) =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var hsv = HsvColors.FromArgb(color, greyHue);
                var back = HsvColors.ToRgb(hsv);
                var grey = ((color >> RedShift) & ChannelMask) == ((color >> GreenShift) & ChannelMask)
                    && ((color >> GreenShift) & ChannelMask) == (color & ChannelMask);
                return IsWithinASlack(back, color | ColorMath.Opaque)
                    && hsv.Saturation is >= 0 and <= 1
                    && hsv.Value is >= 0 and <= 1
                    && (grey ? hsv.Saturation == 0 && hsv.Hue.CompareTo(greyHue) == 0 : hsv.Hue is >= 0 and < FullTurn + 1);
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Verifies any hue, saturation and value, however wild, turns into an opaque colour, and an alpha is clamped into its byte.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyHsv_TurnsIntoAColorWithTheAlphaGiven()
    {
        var checkedCases = 0;
        Gen.Select(Hues, Levels, Levels, Alphas).Sample(
            (hue, saturation, value, alpha) =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var hsv = new HsvColor(hue, saturation, value);
                var rgb = HsvColors.ToRgb(hsv);
                var argb = HsvColors.ToArgb(hsv, alpha);
                return ColorMath.AlphaOf(rgb) == ChannelMask
                    && ColorMath.AlphaOf(argb) == (uint)Math.Clamp(alpha, 0, (int)ChannelMax)
                    && (argb & ColorMath.ColorMask) == (rgb & ColorMath.ColorMask);
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Verifies a pure hue is a colour at full saturation and value: one channel full, one empty, and the same a full turn on.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyHue_GivesAPureColor()
    {
        var checkedCases = 0;
        Gen.Float[-FullTurn * MostTurns, FullTurn * MostTurns].Sample(
            hue =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var pure = HsvColors.ToPure(hue);
                var channels = new[] { (int)((pure >> RedShift) & ChannelMask), (int)((pure >> GreenShift) & ChannelMask), (int)(pure & ChannelMask) };
                var turned = HsvColors.ToPure(hue + FullTurn);
                return channels.Max() == (int)ChannelMax && channels.Min() == 0 && pure == HsvColors.ToRgb(new(hue, 1, 1)) && IsWithinASlack(turned, pure);
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Makes an opaque grey.</summary>
    /// <param name="level">The level of every channel.</param>
    /// <returns>The colour.</returns>
    private static uint Grey(byte level) => ColorMath.Opaque | (uint)(level << RedShift) | (uint)(level << GreenShift) | level;

    /// <summary>Tells whether two colours differ by no more than a step in any channel.</summary>
    /// <param name="first">One colour.</param>
    /// <param name="second">The other colour.</param>
    /// <returns><see langword="true"/> when they are alike.</returns>
    private static bool IsWithinASlack(uint first, uint second)
    {
        for (var shift = 0; shift <= AlphaShift; shift += GreenShift)
        {
            if (Math.Abs((int)((first >> shift) & ChannelMask) - (int)((second >> shift) & ChannelMask)) > ChannelSlack)
            {
                return false;
            }
        }

        return true;
    }
}
