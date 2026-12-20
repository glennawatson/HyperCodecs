// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks the lightness form of a colour and its change to and from the value form.</summary>
public sealed class HslColorsTests
{
    /// <summary>How close two shares have to be to count as the same.</summary>
    private const double Slack = 0.001;

    /// <summary>A hue of green.</summary>
    private const float GreenHue = 120;

    /// <summary>A share that is neither none nor all.</summary>
    private const float Part = 0.3F;

    /// <summary>A share above 1.</summary>
    private const float TooMuch = 4;

    /// <summary>A share below 0.</summary>
    private const float TooLittle = -2;

    /// <summary>Half of a whole.</summary>
    private const float Middle = 0.5F;

    /// <summary>Pure red, opaque.</summary>
    private const uint Red = 0xFFFF0000;

    /// <summary>Verifies pure red is half lightness at full saturation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromHsv_PureRed_IsHalfLight()
    {
        var hsl = HslColors.FromHsv(new(0, 1, 1));

        using (Assert.Multiple())
        {
            await Assert.That((double)hsl.Saturation).IsEqualTo(1).Within(Slack);
            await Assert.That((double)hsl.Lightness).IsEqualTo(Middle).Within(Slack);
        }
    }

    /// <summary>Verifies white and black have no saturation, in lightness, at the two ends.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromHsv_WhiteAndBlack_AreTheEnds()
    {
        var white = HslColors.FromHsv(new(GreenHue, 0, 1));
        var black = HslColors.FromHsv(new(GreenHue, 1, 0));

        using (Assert.Multiple())
        {
            await Assert.That(white.Lightness).IsEqualTo(1F);
            await Assert.That(white.Saturation).IsEqualTo(0F);
            await Assert.That(black.Lightness).IsEqualTo(0F);
            await Assert.That(black.Saturation).IsEqualTo(0F);
            await Assert.That(black.Hue).IsEqualTo(GreenHue);
        }
    }

    /// <summary>Verifies the two forms of a colour change back to each other.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToHsv_ReturnsWhatFromHsvStarted()
    {
        var start = new HsvColor(GreenHue, Part, Middle);

        var back = HslColors.ToHsv(HslColors.FromHsv(start));

        using (Assert.Multiple())
        {
            await Assert.That((double)back.Saturation).IsEqualTo(Part).Within(Slack);
            await Assert.That((double)back.Value).IsEqualTo(Middle).Within(Slack);
            await Assert.That(back.Hue).IsEqualTo(GreenHue);
        }
    }

    /// <summary>Verifies black in lightness has no value to take a saturation from.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToHsv_Black_HasNoSaturation()
    {
        var hsv = HslColors.ToHsv(new(GreenHue, 1, 0));

        using (Assert.Multiple())
        {
            await Assert.That(hsv.Value).IsEqualTo(0F);
            await Assert.That(hsv.Saturation).IsEqualTo(0F);
        }
    }

    /// <summary>Verifies shares outside their ranges, and ones that are not numbers, are kept within them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToHsv_OutOfRangeShares_AreKeptWithin()
    {
        var high = HslColors.ToHsv(new(0, TooMuch, TooMuch));
        var low = HslColors.ToHsv(new(0, TooLittle, TooLittle));
        var none = HslColors.ToHsv(new(0, float.NaN, float.NaN));

        using (Assert.Multiple())
        {
            await Assert.That(high.Value).IsEqualTo(1F);
            await Assert.That(low.Value).IsEqualTo(0F);
            await Assert.That(none.Value).IsEqualTo(0F);
        }
    }

    /// <summary>Verifies a colour in lightness turns into the same RGB as in value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToRgb_PureRed_IsRed() => await Assert.That(HslColors.ToRgb(new(0, 1, Middle))).IsEqualTo(Red);

    /// <summary>Verifies the colour in value form of a colour in lightness form reads the same from its own RGB.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromHsv_OfAnRgb_RoundTripsThroughRgb()
    {
        var hsv = HsvColors.FromArgb(Red, 0);

        var rgb = HslColors.ToRgb(HslColors.FromHsv(hsv));

        await Assert.That(rgb).IsEqualTo(Red);
    }
}
