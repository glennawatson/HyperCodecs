// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The luma and colour-difference samples of one pixel, worked out slowly to check the decoder's fast path.</summary>
/// <param name="Luma">The luma sample.</param>
/// <param name="BlueDifference">The blue-difference sample.</param>
/// <param name="RedDifference">The red-difference sample.</param>
internal readonly record struct ScreenVideoReference(byte Luma, byte BlueDifference, byte RedDifference)
{
    /// <summary>The scale of the weights.</summary>
    private const long Scale = 65_536;

    /// <summary>Half the scale, added to round to the nearest sample.</summary>
    private const long HalfScale = 32_768;

    /// <summary>The value of a colour-difference sample with no colour.</summary>
    private const long Center = 128;

    /// <summary>The weights of red, green and blue in luma.</summary>
    private static readonly Weights LumaWeights = new(19_595, 38_470, 7_471);

    /// <summary>The weights of red, green and blue in the blue difference.</summary>
    private static readonly Weights BlueWeights = new(-11_058, -21_710, 32_768);

    /// <summary>The weights of red, green and blue in the red difference.</summary>
    private static readonly Weights RedWeights = new(32_768, -27_439, -5_329);

    /// <summary>Converts a pixel to full-range BT.601, rounding to the nearest sample.</summary>
    /// <param name="blue">The blue byte.</param>
    /// <param name="green">The green byte.</param>
    /// <param name="red">The red byte.</param>
    /// <returns>The samples.</returns>
    internal static ScreenVideoReference Convert(byte blue, byte green, byte red) =>
        new(Round(LumaWeights, red, green, blue, 0), Round(BlueWeights, red, green, blue, Center), Round(RedWeights, red, green, blue, Center));

    /// <summary>Applies a row of weights.</summary>
    /// <param name="weights">The weights of red, green and blue.</param>
    /// <param name="red">The red byte.</param>
    /// <param name="green">The green byte.</param>
    /// <param name="blue">The blue byte.</param>
    /// <param name="offset">The value added to the weighted sum.</param>
    /// <returns>The sample, from 0 to 255.</returns>
    private static byte Round(Weights weights, byte red, byte green, byte blue, long offset)
    {
        var sum = (weights.Red * red) + (weights.Green * green) + (weights.Blue * blue);
        var value = offset + (long)Math.Floor((double)(sum + HalfScale) / Scale);
        return (byte)Math.Clamp(value, 0, byte.MaxValue);
    }

    /// <summary>The weights of the three channels in one output sample.</summary>
    /// <param name="Red">The weight of red.</param>
    /// <param name="Green">The weight of green.</param>
    /// <param name="Blue">The weight of blue.</param>
    private readonly record struct Weights(long Red, long Green, long Blue);
}
