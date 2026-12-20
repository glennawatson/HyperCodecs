// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks the colour helpers against plain rounded arithmetic over every input they document.</summary>
public sealed class PremultipliedColorFuzzTests
{
    /// <summary>The largest channel value.</summary>
    private const int ChannelMax = 255;

    /// <summary>The bytes of one pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 2_000;

    /// <summary>Verifies that dividing any product of two channels by 255 rounds to the nearest whole number, as plain division does.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DivideBy255_EveryProduct_RoundsToNearest()
    {
        int[] wrong = [.. Enumerable.Range(0, (ChannelMax * ChannelMax) + 1).Where(static product => PremultipliedColor.DivideBy255(product) != Rounded(product))];

        await Assert.That(wrong).IsEmpty();
    }

    /// <summary>Verifies that premultiplying any colour scales each channel by its alpha, and that the vertex form only swaps red and blue.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromArgb_AnyColour_ScalesEachChannelByAlpha()
    {
        var checkedCases = 0;
        Gen.UInt.Sample(
            argb =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var alpha = (int)(argb >> 24);
                var expected = ((uint)alpha << 24)
                    | ((uint)Rounded((int)((argb >> 16) & ChannelMax) * alpha) << 16)
                    | ((uint)Rounded((int)((argb >> 8) & ChannelMax) * alpha) << 8)
                    | (uint)Rounded((int)(argb & ChannelMax) * alpha);
                var swapped = (expected & 0xFF00FF00) | ((expected >> 16) & ChannelMax) | ((expected & ChannelMax) << 16);
                return PremultipliedColor.FromArgb(argb) == expected && PremultipliedColor.ToVertexColor(argb) == swapped;
            },
            iter: Cases);

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>
    /// Verifies that HyperCodecs, given the colour <see cref="PremultipliedColor.ToBgraImageColor"/> makes, paints exactly the BGRA pixel
    /// the backends premultiply themselves, so a colour comes out the same on the CPU and on each GPU.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToBgraImageColor_AnyColour_PaintsThePremultipliedBgraPixel()
    {
        var checkedCases = 0;
        var onePixel = new ImageSize(1, 1);
        Gen.UInt.Sample(
            argb =>
            {
                _ = Interlocked.Increment(ref checkedCases);
                var pixel = new byte[PixelBytes];
                ImageFill.Fill(pixel, new(onePixel, PixelBytes), ImageRectangle.Cover(onePixel), PremultipliedColor.ToBgraImageColor(argb), ImageBlendMode.Source, CancellationToken.None);
                return BitConverter.ToUInt32(pixel) == PremultipliedColor.FromArgb(argb);
            },
            iter: Cases,
            print: static argb => $"{argb:X8}");

        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Divides by 255 the plain way, rounding to the nearest; a product of whole numbers never lands on a half.</summary>
    /// <param name="product">The product.</param>
    /// <returns>The rounded quotient.</returns>
    private static int Rounded(int product) => (int)Math.Round(product / (double)ChannelMax);
}
