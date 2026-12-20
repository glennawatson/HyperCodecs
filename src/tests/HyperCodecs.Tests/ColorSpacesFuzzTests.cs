// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Gives the colour spaces generated colours and numbers.</summary>
public sealed class ColorSpacesFuzzTests
{
    /// <summary>The most a channel may differ after a trip through another colour space.</summary>
    private const int ChannelSlack = 1;

    /// <summary>The bits of one channel.</summary>
    private const uint ChannelMask = 0xFF;

    /// <summary>The bits to move red up to its place in a colour.</summary>
    private const int RedShift = 16;

    /// <summary>The bits to move green up to its place in a colour.</summary>
    private const int GreenShift = 8;

    /// <summary>The bits to move alpha up to its place in a colour.</summary>
    private const int AlphaShift = 24;

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 2_000;

    /// <summary>Verifies any solid colour comes back from value form and lightness form to within a step of a channel.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyColor_RoundTripsThroughHsvAndHsl()
    {
        var checkedCases = 0;
        Gen.UInt.Sample(
            color =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var hsv = HsvColors.FromArgb(color, 0);
                var solid = color | ColorMath.Opaque;
                return Near(HsvColors.ToRgb(hsv), solid) && Near(HslColors.ToRgb(HslColors.FromHsv(hsv)), solid);
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Verifies any numbers, not numbers and out of range shares included, make an opaque colour and shares in range.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnyShares_MakeAnOpaqueColour()
    {
        var checkedCases = 0;
        Gen.Float.Select(Gen.Float, Gen.Float).Sample(
            (hue, saturation, value) =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var share = new HslColor(hue, saturation, value);
                var hsv = HslColors.ToHsv(share);
                return HsvColors.ToRgb(new(hue, saturation, value)) >> AlphaShift == ChannelMask
                    && HslColors.ToRgb(share) >> AlphaShift == ChannelMask
                    && hsv.Value is >= 0 and <= 1
                    && hsv.Saturation is >= 0 and <= 1;
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Gets whether two colours are within a step of a channel of each other.</summary>
    /// <param name="left">One colour.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true"/> when they are near.</returns>
    private static bool Near(uint left, uint right) =>
        Math.Abs((int)((left >> RedShift) & ChannelMask) - (int)((right >> RedShift) & ChannelMask)) <= ChannelSlack
        && Math.Abs((int)((left >> GreenShift) & ChannelMask) - (int)((right >> GreenShift) & ChannelMask)) <= ChannelSlack
        && Math.Abs((int)(left & ChannelMask) - (int)(right & ChannelMask)) <= ChannelSlack;
}
