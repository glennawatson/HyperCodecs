// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Tests for making colours from the numbers other code uses, and reading them back.</summary>
public sealed class ArgbTests
{
    /// <summary>The bits of a colour without its alpha.</summary>
    private const uint ColorBits = 0x00FFFFFF;

    /// <summary>Full alpha.</summary>
    private const uint Opaque = 0xFF000000;

    /// <summary>The largest value of a channel.</summary>
    private const float ChannelMax = 255;

    /// <summary>Verifies red, green, blue and alpha go to their own places, to the nearest step, and are kept in range.</summary>
    /// <param name="red">Red.</param>
    /// <param name="green">Green.</param>
    /// <param name="blue">Blue.</param>
    /// <param name="alpha">Alpha.</param>
    /// <param name="expected">The colour.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1F, 0F, 0F, 1F, 0xFFFF0000U)]
    [Arguments(0F, 1F, 0F, 1F, 0xFF00FF00U)]
    [Arguments(0F, 0F, 1F, 0F, 0x000000FFU)]
    [Arguments(0.5F, 0.25F, 0.75F, 0.5F, 0x808040BFU)]
    [Arguments(2F, -1F, float.NaN, float.PositiveInfinity, 0xFFFF0000U)]
    public async Task FromRgba_PacksTheChannels(float red, float green, float blue, float alpha, uint expected)
    {
        await Assert.That(Argb.FromRgba(red, green, blue, alpha)).IsEqualTo(expected);
        await Assert.That(Argb.FromRgba(new(red, green, blue, alpha))).IsEqualTo(expected);
        await Assert.That(Argb.FromRgb(red, green, blue)).IsEqualTo(Opaque | (expected & ColorBits));
        await Assert.That(Argb.FromRgb(new(red, green, blue))).IsEqualTo(Opaque | (expected & ColorBits));
    }

    /// <summary>Verifies hues in value and lightness form give the colours design tools give.</summary>
    /// <param name="hue">The hue.</param>
    /// <param name="value">The value.</param>
    /// <param name="lightness">The lightness of the same colour.</param>
    /// <param name="expected">The colour without its alpha.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0F, 1F, 0.5F, 0xFF0000U)]
    [Arguments(120F, 1F, 0.5F, 0x00FF00U)]
    [Arguments(240F, 1F, 0.5F, 0x0000FFU)]
    [Arguments(420F, 1F, 0.5F, 0xFFFF00U)]
    [Arguments(-60F, 1F, 0.5F, 0xFF00FFU)]
    [Arguments(0F, 0F, 0F, 0x000000U)]
    public async Task FromHue_GivesTheColour(float hue, float value, float lightness, uint expected)
    {
        const float half = 0.5F;
        const uint halfAlpha = 0x80000000;

        await Assert.That(Argb.FromHsv(hue, 1, value)).IsEqualTo(Opaque | expected);
        await Assert.That(Argb.FromHsva(hue, 1, value, half)).IsEqualTo(halfAlpha | expected);
        await Assert.That(Argb.FromHsl(hue, 1, lightness)).IsEqualTo(Opaque | expected);
        await Assert.That(Argb.FromHsla(hue, 1, lightness, half)).IsEqualTo(halfAlpha | expected);
    }

    /// <summary>Verifies every colour read as numbers and made again is the same colour, in each form.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EveryColour_ComesBackFromEachForm()
    {
        Gen.UInt.Sample(static argb =>
        {
            var alpha = (argb >> 24) / ChannelMax;
            var hsv = Argb.ToHsv(argb);
            var hsl = Argb.ToHsl(argb);
            return Argb.FromRgba(Argb.ToRgba(argb)) == argb
                && Argb.FromBytes((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24)) == argb
                && Argb.FromHsva(hsv.Hue, hsv.Saturation, hsv.Value, alpha) == argb
                && Argb.FromHsla(hsl.Hue, hsl.Saturation, hsl.Lightness, alpha) == argb;
        });

        await Assert.That(Argb.ToHsl(uint.MaxValue)).IsEqualTo(new(0, 0, 1));
    }
}
