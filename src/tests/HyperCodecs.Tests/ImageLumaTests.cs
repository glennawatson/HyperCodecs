// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks that the brightness of pixels matches the weighted sum of their colours, for every size of run the vector paths and the scalar tail handle.</summary>
public sealed class ImageLumaTests
{
    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>The most pixels a generated run has, which is past the two vector steps and their tails.</summary>
    private const int MostPixels = 200;

    /// <summary>The generated runs.</summary>
    private const int Cases = 2_000;

    /// <summary>The pixels of a short destination's test sample, and so the destination's length.</summary>
    private const int ShortLength = 2;

    /// <summary>How many times longer the pixels are than the short destination.</summary>
    private const int TwiceTheDestination = 2;

    /// <summary>The weight of red.</summary>
    private const int RedWeight = 77;

    /// <summary>The weight of green.</summary>
    private const int GreenWeight = 150;

    /// <summary>The weight of blue.</summary>
    private const int BlueWeight = 29;

    /// <summary>The shift that divides the weighted sum by 256.</summary>
    private const int WeightShift = 8;

    /// <summary>The place of red in a pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>The place of green in a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The place of alpha in a pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The pixels in a run that covers one step of both vector paths and a tail.</summary>
    private const int StepAndTail = 37;

    /// <summary>The first pixel of the sample run's second half.</summary>
    private const int Midpoint = 100;

    /// <summary>Verifies every pixel of a run of any length is the weighted sum of its colours, whatever its alpha.</summary>
    [Test]
    public void FromBgra_AnyRun_IsTheWeightedSumOfTheColours() =>
        Gen.Byte.Array[BytesPerPixel, MostPixels * BytesPerPixel].Where(static bytes => bytes.Length % BytesPerPixel == 0).Sample(Matches, seed: "4kPq8Zr1tM2x", iter: Cases, threads: 1);

    /// <summary>Verifies white gives full brightness, black none, and the alpha of a pixel plays no part.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromBgra_WhiteBlackAndAlpha_GiveFullNoneAndNoChange()
    {
        byte[] pixels = [byte.MaxValue, byte.MaxValue, byte.MaxValue, 0, 0, 0, 0, byte.MaxValue];
        var luma = new byte[ShortLength];

        ImageLuma.FromBgra(pixels, luma);

        await Assert.That(luma[0]).IsEqualTo(byte.MaxValue);
        await Assert.That(luma[1]).IsEqualTo((byte)0);
        await Assert.That(pixels[AlphaOffset]).IsEqualTo((byte)0);
    }

    /// <summary>Verifies a destination shorter than the pixels limits the conversion, and nothing past it is written.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromBgra_ShortDestination_StopsThere()
    {
        var pixels = new byte[Midpoint * TwiceTheDestination * BytesPerPixel];
        pixels.AsSpan().Fill(byte.MaxValue);
        var luma = new byte[Midpoint];

        ImageLuma.FromBgra(pixels, luma);

        await Assert.That(luma[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Verifies a run of pixels cut short in the middle of a pixel only converts the whole pixels.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FromBgra_PartialLastPixel_IsLeftOut()
    {
        var pixels = new byte[(StepAndTail * BytesPerPixel) + GreenOffset];
        pixels.AsSpan().Fill(byte.MaxValue);
        var luma = new byte[StepAndTail + 1];

        ImageLuma.FromBgra(pixels, luma);

        await Assert.That(luma[StepAndTail - 1]).IsEqualTo(byte.MaxValue);
        await Assert.That(luma[StepAndTail]).IsEqualTo((byte)0);
    }

    /// <summary>Compares every converted pixel with the weighted sum of its colours.</summary>
    /// <param name="bytes">The pixels.</param>
    /// <returns>Whether every pixel matches.</returns>
    private static bool Matches(byte[] bytes)
    {
        var luma = new byte[bytes.Length / BytesPerPixel];
        ImageLuma.FromBgra(bytes, luma);
        for (var i = 0; i < luma.Length; i++)
        {
            var at = i * BytesPerPixel;
            var expected = (byte)(((bytes[at] * BlueWeight) + (bytes[at + GreenOffset] * GreenWeight) + (bytes[at + RedOffset] * RedWeight)) >> WeightShift);
            if (luma[i] != expected)
            {
                return false;
            }
        }

        return true;
    }
}
