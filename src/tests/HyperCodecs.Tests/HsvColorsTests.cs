// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks the conversions between colours and hue, saturation and value.</summary>
public sealed class HsvColorsTests
{
    /// <summary>The tolerance of a number read back from a colour.</summary>
    private const double Tolerance = 0.01;

    /// <summary>A hue of a full turn, which is red again.</summary>
    private const float FullTurn = 360;

    /// <summary>A hue a sixth of a turn back from red, which is magenta.</summary>
    private const float BackSixth = -60;

    /// <summary>A hue a sixth of a turn past a full turn, which is yellow.</summary>
    private const float PastTurn = 420;

    /// <summary>A hue of green.</summary>
    private const float Green = 120;

    /// <summary>A hue given to colours that have none.</summary>
    private const float GivenHue = 200;

    /// <summary>The hue of magenta, below which a colour just short of red is not.</summary>
    private const double MagentaHue = 300;

    /// <summary>A saturation or value above the most.</summary>
    private const float TooMuch = 5;

    /// <summary>A saturation or value below the least.</summary>
    private const float TooLittle = -5;

    /// <summary>An alpha above the most.</summary>
    private const int TooMuchAlpha = 999;

    /// <summary>An alpha below the least.</summary>
    private const int NegativeAlpha = -4;

    /// <summary>The alpha of a half see-through colour.</summary>
    private const int HalfAlpha = 0x80;

    /// <summary>The saturation of a dim colour used in a test.</summary>
    private const double DimSaturation = 2.0 / 3;

    /// <summary>The value of that dim colour.</summary>
    private const double DimValue = 96 / 255.0;

    /// <summary>Verifies the corners of the colour hexagon and the greys come out as the exact colours.</summary>
    /// <param name="hue">The hue in degrees.</param>
    /// <param name="saturation">The saturation.</param>
    /// <param name="value">The value.</param>
    /// <param name="expected">The colour expected.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0F, 1F, 1F, 0xFFFF0000U)]
    [Arguments(60F, 1F, 1F, 0xFFFFFF00U)]
    [Arguments(120F, 1F, 1F, 0xFF00FF00U)]
    [Arguments(180F, 1F, 1F, 0xFF00FFFFU)]
    [Arguments(240F, 1F, 1F, 0xFF0000FFU)]
    [Arguments(300F, 1F, 1F, 0xFFFF00FFU)]
    [Arguments(0F, 0F, 1F, 0xFFFFFFFFU)]
    [Arguments(90F, 0F, 0F, 0xFF000000U)]
    [Arguments(0F, 0F, 0.5F, 0xFF808080U)]
    public async Task ToRgb_CornersAndGreys_AreExact(float hue, float saturation, float value, uint expected) =>
        await Assert.That(HsvColors.ToRgb(new(hue, saturation, value))).IsEqualTo(expected);

    /// <summary>Verifies a full turn and a turn the other way land on the hues they stand for.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToRgb_HueOutsideTheTurn_Wraps()
    {
        using (Assert.Multiple())
        {
            await Assert.That(HsvColors.ToRgb(new(FullTurn, 1, 1))).IsEqualTo(0xFFFF0000U);
            await Assert.That(HsvColors.ToRgb(new(BackSixth, 1, 1))).IsEqualTo(0xFFFF00FFU);
            await Assert.That(HsvColors.ToRgb(new(PastTurn, 1, 1))).IsEqualTo(0xFFFFFF00U);
        }
    }

    /// <summary>Verifies a hue just below zero is red, not the magenta of the sixth sector it rounds into; the fuzz tests found it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToRgb_HueJustBelowZero_IsRed() =>
        await Assert.That(HsvColors.ToRgb(new(-6.3E-44F, 1, 1))).IsEqualTo(0xFFFF0000U);

    /// <summary>Verifies numbers that are not numbers, and saturation or value out of range, are kept within what a colour can be.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToRgb_UnusableNumbers_AreKeptWithinRange()
    {
        using (Assert.Multiple())
        {
            await Assert.That(HsvColors.ToRgb(new(float.NaN, 1, 1))).IsEqualTo(0xFFFF0000U);
            await Assert.That(HsvColors.ToRgb(new(float.PositiveInfinity, 1, 1))).IsEqualTo(0xFFFF0000U);
            await Assert.That(HsvColors.ToRgb(new(0, float.NaN, 1))).IsEqualTo(0xFFFFFFFFU);
            await Assert.That(HsvColors.ToRgb(new(0, 1, float.NaN))).IsEqualTo(0xFF000000U);
            await Assert.That(HsvColors.ToRgb(new(0, TooMuch, TooMuch))).IsEqualTo(0xFFFF0000U);
            await Assert.That(HsvColors.ToRgb(new(0, TooLittle, TooLittle))).IsEqualTo(0xFF000000U);
        }
    }

    /// <summary>Verifies the alpha is placed on top of the colour and kept within a byte.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToArgb_PutsTheAlphaOnTop()
    {
        using (Assert.Multiple())
        {
            await Assert.That(HsvColors.ToArgb(new(0, 1, 1), HalfAlpha)).IsEqualTo(0x80FF0000U);
            await Assert.That(HsvColors.ToArgb(new(0, 1, 1), TooMuchAlpha)).IsEqualTo(0xFFFF0000U);
            await Assert.That(HsvColors.ToArgb(new(0, 1, 1), NegativeAlpha)).IsEqualTo(0x00FF0000U);
        }
    }

    /// <summary>Verifies a pure hue is the colour at full saturation and value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToPure_IsFullSaturationAndValue() => await Assert.That(HsvColors.ToPure(Green)).IsEqualTo(0xFF00FF00U);

    /// <summary>Verifies each corner of the hexagon reads back as its hue.</summary>
    /// <param name="argb">The colour.</param>
    /// <param name="hue">The hue expected.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0xFFFF0000U, 0.0)]
    [Arguments(0xFFFFFF00U, 60.0)]
    [Arguments(0xFF00FF00U, 120.0)]
    [Arguments(0xFF00FFFFU, 180.0)]
    [Arguments(0xFF0000FFU, 240.0)]
    [Arguments(0xFFFF00FFU, 300.0)]
    public async Task FromArgb_Corners_ReadTheirHue(uint argb, double hue)
    {
        var read = HsvColors.FromArgb(argb, 0);

        using (Assert.Multiple())
        {
            await Assert.That((double)read.Hue).IsEqualTo(hue).Within(Tolerance);
            await Assert.That(read.Saturation).IsEqualTo(1F);
            await Assert.That(read.Value).IsEqualTo(1F);
        }
    }

    /// <summary>Verifies a colour just short of red from the magenta side reads a hue below a full turn, not a negative one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromArgb_MagentaSideOfRed_ReadsAHueBelowAFullTurn()
    {
        var read = HsvColors.FromArgb(0xFFFF0080, 0);

        await Assert.That((double)read.Hue).IsGreaterThan(MagentaHue).And.IsLessThan(FullTurn);
    }

    /// <summary>Verifies a colour that has no hue keeps the hue it was given, so the hue bar does not jump when the square reaches black or grey.</summary>
    /// <param name="argb">The grey, black or white.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0xFF000000U)]
    [Arguments(0xFF808080U)]
    [Arguments(0xFFFFFFFFU)]
    public async Task FromArgb_Greys_KeepTheGivenHue(uint argb) => await Assert.That(HsvColors.FromArgb(argb, GivenHue).Hue).IsEqualTo(GivenHue);

    /// <summary>Verifies the saturation and value of a dim, washed colour.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromArgb_DimColour_ReadsSaturationAndValue()
    {
        var read = HsvColors.FromArgb(0xFF204060, 0);

        using (Assert.Multiple())
        {
            await Assert.That((double)read.Saturation).IsEqualTo(DimSaturation).Within(Tolerance);
            await Assert.That((double)read.Value).IsEqualTo(DimValue).Within(Tolerance);
        }
    }
}
