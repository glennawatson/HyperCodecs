// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>Colour arithmetic every render backend shares, so a colour comes out the same on the CPU and on each GPU.</summary>
public static class PremultipliedColor
{
    /// <summary>The largest channel value.</summary>
    private const uint ChannelMax = 255;

    /// <summary>Half of 256, added before the divide by 255 so it rounds to nearest.</summary>
    private const int RoundingBias = 128;

    /// <summary>The shift that divides by 256.</summary>
    private const int ByteShift = 8;

    /// <summary>The bit shift of the alpha channel in 0xAARRGGBB.</summary>
    private const int AlphaShift = 24;

    /// <summary>The bit shift of the red channel in 0xAARRGGBB.</summary>
    private const int RedShift = 16;

    /// <summary>The bit shift of the green channel in 0xAARRGGBB.</summary>
    private const int GreenShift = 8;

    /// <summary>The mask of the alpha and green channels, which keep their place when red and blue swap.</summary>
    private const uint AlphaGreenMask = 0xFF00FF00;

    /// <summary>Divides a product of two channel values by 255 and rounds to nearest, without a division.</summary>
    /// <param name="product">The product, at most 255 * 255.</param>
    /// <returns>The rounded quotient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int DivideBy255(int product)
    {
        var biased = product + RoundingBias;
        return (biased + (biased >> ByteShift)) >> ByteShift;
    }

    /// <summary>Multiplies the colour channels of a 0xAARRGGBB colour by its alpha.</summary>
    /// <param name="argb">The colour.</param>
    /// <returns>The premultiplied colour, still as 0xAARRGGBB.</returns>
    public static uint FromArgb(uint argb)
    {
        var alpha = argb >> AlphaShift;
        var red = (uint)DivideBy255((int)(((argb >> RedShift) & ChannelMax) * alpha));
        var green = (uint)DivideBy255((int)(((argb >> GreenShift) & ChannelMax) * alpha));
        var blue = (uint)DivideBy255((int)((argb & ChannelMax) * alpha));
        return (alpha << AlphaShift) | (red << RedShift) | (green << GreenShift) | blue;
    }

    /// <summary>Converts a 0xAARRGGBB colour to the HyperCodecs colour that paints it into a premultiplied BGRA buffer.</summary>
    /// <param name="argb">The colour.</param>
    /// <returns>The colour to give HyperCodecs.</returns>
    public static ImageColor ToBgraImageColor(uint argb)
    {
        // HyperCodecs paints red into the first byte of each pixel, where a BGRA buffer keeps blue, so red and blue trade places.
        return new((byte)argb, (byte)(argb >> GreenShift), (byte)(argb >> RedShift), (byte)(argb >> AlphaShift));
    }

    /// <summary>Converts a 0xAARRGGBB colour to the premultiplied vertex colour of the GPU backends, which has red in the low byte.</summary>
    /// <param name="argb">The colour.</param>
    /// <returns>The vertex colour.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint ToVertexColor(uint argb) => SwapRedBlue(FromArgb(argb));

    /// <summary>Swaps the lowest and third bytes of a pixel read as a little endian integer, keeping the other two in place.</summary>
    /// <param name="pixel">The pixel.</param>
    /// <returns>The pixel with its first and third bytes swapped.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint SwapRedBlue(uint pixel) => (pixel & AlphaGreenMask) | ((pixel >> RedShift) & ChannelMax) | ((pixel & ChannelMax) << RedShift);
}
