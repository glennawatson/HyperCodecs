// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks every blend and operator against a double-precision reading of W3C Compositing and Blending Level 1.</summary>
public sealed class ImageCompositeFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 3_000;

    /// <summary>The pixels in each generated row, enough to reach every vector path.</summary>
    private const int Width = 19;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The largest blend.</summary>
    private const int LastBlend = (int)ImageLayerBlend.Luminosity;

    /// <summary>The largest operator.</summary>
    private const int LastOperator = (int)ImageCompositeOperator.Lighter;

    /// <summary>The largest channel.</summary>
    private const double ChannelMax = 255;

    /// <summary>Added before taking the floor so values round to nearest.</summary>
    private const double Half = 0.5;

    /// <summary>Opacity steps.</summary>
    private const int OpacitySteps = 4;

    /// <summary>The allowed difference from the reference: one step of rounding, and one more where the non-separable blends clip near a channel boundary.</summary>
    private const int Leeway = 2;

    /// <summary>Gets generated composites.</summary>
    private static Gen<CompositeCase> Composites { get; } =
        Gen.Select(Gen.Int[0, LastBlend], Gen.Int[0, LastOperator], Gen.Int[0, OpacitySteps], Gen.Int, static (blend, op, opacity, seed) =>
            new CompositeCase(new((ImageLayerBlend)blend, (ImageCompositeOperator)op, opacity / (float)OpacitySteps), seed));

    /// <summary>Checks every generated composite is within the leeway of the reference on every channel.</summary>
    [Test]
    public void Draw_GeneratedLayers_MatchTheSpecification() =>
        Composites.Sample(Matches, seed: "3kNf8Wq2mZ1d", iter: Cases, threads: 1);

    /// <summary>Composites one generated row and compares it with the reference.</summary>
    /// <param name="compositeCase">The case.</param>
    /// <returns>Whether every channel is within the leeway.</returns>
    private static bool Matches(CompositeCase compositeCase)
    {
        var below = RandomPremultiplied(compositeCase.Seed);
        var above = RandomPremultiplied(compositeCase.Seed ^ int.MaxValue);
        var result = below.ToArray();
        var layout = ImageBufferLayout.Packed(new(Width, 1));
        ImageComposite.Draw(result, layout, above, layout, new(0, 0, compositeCase.Options), CancellationToken.None);
        for (var at = 0; at < result.Length; at += PixelBytes)
        {
            var expected = Reference(below.AsSpan(at, PixelBytes), above.AsSpan(at, PixelBytes), compositeCase.Options);
            for (var channel = 0; channel < PixelBytes; channel++)
            {
                if (Math.Abs(result[at + channel] - expected[channel]) > Leeway)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Composites one pixel by the formulas of sections 5.8, 9 and 10.</summary>
    /// <param name="below">The premultiplied backdrop.</param>
    /// <param name="above">The premultiplied layer.</param>
    /// <param name="options">The options.</param>
    /// <returns>The rounded premultiplied result.</returns>
    private static int[] Reference(ReadOnlySpan<byte> below, ReadOnlySpan<byte> above, ImageCompositeOptions options)
    {
        var sourceAlpha = above[AlphaIndex] / ChannelMax * options.Opacity;
        var backdropAlpha = below[AlphaIndex] / ChannelMax;
        var source = new double[AlphaIndex];
        var backdrop = new double[AlphaIndex];
        for (var channel = 0; channel < AlphaIndex; channel++)
        {
            source[channel] = sourceAlpha > 0 ? above[channel] / ChannelMax * options.Opacity / sourceAlpha : 0;
            backdrop[channel] = backdropAlpha > 0 ? below[channel] / ChannelMax / backdropAlpha : 0;
        }

        var mixed = CompositeReference.Blend(options.Blend, backdrop, source);
        var (sourceFactor, backdropFactor) = CompositeReference.Factors(options.Operator, sourceAlpha, backdropAlpha);
        var alpha = Math.Clamp((sourceAlpha * sourceFactor) + (backdropAlpha * backdropFactor), 0, 1);
        var result = new int[PixelBytes];
        for (var channel = 0; channel < AlphaIndex; channel++)
        {
            var colour = ((1 - backdropAlpha) * source[channel]) + (backdropAlpha * mixed[channel]);
            var value = (sourceAlpha * colour * sourceFactor) + (below[channel] / ChannelMax * backdropFactor);
            result[channel] = (int)Math.Floor((Math.Min(Math.Clamp(value, 0, 1), alpha) * ChannelMax) + Half);
        }

        result[AlphaIndex] = (int)Math.Floor((alpha * ChannelMax) + Half);
        return result;
    }

    /// <summary>Makes a row of random premultiplied pixels, with some fully transparent and some opaque.</summary>
    /// <param name="seed">The seed.</param>
    /// <returns>The pixels.</returns>
    private static byte[] RandomPremultiplied(int seed)
    {
        const int Kinds = 4;
        var random = new SeededRandom(seed);
        var pixels = new byte[Width * PixelBytes];
        random.NextBytes(pixels);
        for (var at = 0; at < pixels.Length; at += PixelBytes)
        {
            var kind = random.Next(Kinds);
            pixels[at + AlphaIndex] = kind switch
            {
                0 => 0,
                1 => byte.MaxValue,
                _ => pixels[at + AlphaIndex],
            };
            for (var channel = 0; channel < AlphaIndex; channel++)
            {
                pixels[at + channel] = Math.Min(pixels[at + channel], pixels[at + AlphaIndex]);
            }
        }

        return pixels;
    }

    /// <summary>A generated composite.</summary>
    /// <param name="Options">The options.</param>
    /// <param name="Seed">The seed of the pixels.</param>
    private sealed record CompositeCase(ImageCompositeOptions Options, int Seed);
}
