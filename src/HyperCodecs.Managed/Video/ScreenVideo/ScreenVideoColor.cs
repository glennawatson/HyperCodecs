// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>Turns the blue, green and red pixels of a block into full-range BT.601 luma and colour-difference samples, one sample of each for every pixel.</summary>
internal static class ScreenVideoColor
{
    /// <summary>The value of a colour-difference sample that has no colour.</summary>
    internal const int Center = 128;

    /// <summary>The fractional bits of the weights.</summary>
    private const int WeightBits = 16;

    /// <summary>The rounding added before the fractional bits are dropped.</summary>
    private const int Rounding = 1 << (WeightBits - 1);

    /// <summary>The largest sample.</summary>
    private const int Maximum = 255;

    /// <summary>The weight of red in luma.</summary>
    private const int LumaRed = 19_595;

    /// <summary>The weight of green in luma.</summary>
    private const int LumaGreen = 38_470;

    /// <summary>The weight of blue in luma.</summary>
    private const int LumaBlue = 7_471;

    /// <summary>The weight of red in the blue difference.</summary>
    private const int BlueDifferenceRed = -11_058;

    /// <summary>The weight of green in the blue difference.</summary>
    private const int BlueDifferenceGreen = -21_710;

    /// <summary>The weight of blue in the blue difference, and of red in the red difference.</summary>
    private const int Half = 32_768;

    /// <summary>The weight of green in the red difference.</summary>
    private const int RedDifferenceGreen = -27_439;

    /// <summary>The weight of blue in the red difference.</summary>
    private const int RedDifferenceBlue = -5_329;

    /// <summary>Converts the pixels of a block, after they change.</summary>
    /// <param name="state">The picture, which holds the pixels and the samples.</param>
    /// <param name="block">The block.</param>
    internal static void Convert(ScreenVideoState state, in ScreenVideoBlock block)
    {
        var width = state.Geometry.ImageWidth;
        var firstRow = state.Geometry.ImageHeight - block.BottomLine - block.Height;
        for (var row = firstRow; row < firstRow + block.Height; row++)
        {
            var sample = (row * width) + block.X;
            ConvertRun(
                state.Canvas.AsSpan(sample * ScreenVideoPixels.BytesPerPixel, block.Width * ScreenVideoPixels.BytesPerPixel),
                state.Luma.AsSpan(sample, block.Width),
                state.BlueDifference.AsSpan(sample, block.Width),
                state.RedDifference.AsSpan(sample, block.Width));
        }
    }

    /// <summary>Converts a run of pixels.</summary>
    /// <param name="pixels">The blue, green and red bytes of each pixel.</param>
    /// <param name="luma">Receives the luma samples.</param>
    /// <param name="blueDifference">Receives the blue-difference samples.</param>
    /// <param name="redDifference">Receives the red-difference samples.</param>
    private static void ConvertRun(ReadOnlySpan<byte> pixels, Span<byte> luma, Span<byte> blueDifference, Span<byte> redDifference)
    {
        for (var index = 0; index < luma.Length; index++)
        {
            var offset = index * ScreenVideoPixels.BytesPerPixel;
            int blue = pixels[offset];
            int green = pixels[offset + ScreenVideoPixels.GreenOffset];
            int red = pixels[offset + ScreenVideoPixels.RedOffset];
            luma[index] = (byte)(((LumaRed * red) + (LumaGreen * green) + (LumaBlue * blue) + Rounding) >> WeightBits);
            blueDifference[index] = Difference((BlueDifferenceRed * red) + (BlueDifferenceGreen * green) + (Half * blue));
            redDifference[index] = Difference((Half * red) + (RedDifferenceGreen * green) + (RedDifferenceBlue * blue));
        }
    }

    /// <summary>Scales a weighted sum to a colour-difference sample.</summary>
    /// <param name="weighted">The sum of the weighted channels.</param>
    /// <returns>The sample, from 0 to 255.</returns>
    private static byte Difference(int weighted) => (byte)Math.Clamp(Center + ((weighted + Rounding) >> WeightBits), 0, Maximum);
}
