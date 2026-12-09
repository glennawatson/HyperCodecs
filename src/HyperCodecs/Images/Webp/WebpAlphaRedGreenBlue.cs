// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Webp;

/// <summary>Per-channel arithmetic for VP8L numerical ARGB pixels.</summary>
internal static class WebpAlphaRedGreenBlue
{
    /// <summary>The solid black predictor and default opaque pixel.</summary>
    internal const uint Black = 0xFF000000U;

    /// <summary>The starting shift of the alpha channel.</summary>
    internal const int AlphaShift = 24;

    /// <summary>The starting shift of the red channel.</summary>
    internal const int RedShift = 16;

    /// <summary>The starting shift of the green channel.</summary>
    internal const int GreenShift = 8;

    /// <summary>The maximum value of a single channel.</summary>
    internal const int ChannelMask = 0xFF;

    /// <summary>The mask of red and blue lanes.</summary>
    private const uint RedBlue = 0x00FF00FFU;

    /// <summary>The mask of alpha and green lanes.</summary>
    private const uint AlphaGreen = 0xFF00FF00U;

    /// <summary>Clears the least significant bit in each byte before dividing by two.</summary>
    private const uint AverageMask = 0xFEFEFEFEU;

    /// <summary>Packs four channels as a numerical ARGB value.</summary>
    /// <param name="alpha">The alpha sample.</param>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <returns>The packed pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Pack(int alpha, int red, int green, int blue) =>
        (uint)((alpha << AlphaShift) | (red << RedShift) | (green << GreenShift) | blue);

    /// <summary>Adds corresponding bytes modulo 256 without inter-channel carry.</summary>
    /// <param name="left">The first pixel.</param>
    /// <param name="right">The second pixel.</param>
    /// <returns>The per-channel sum.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Add(uint left, uint right)
    {
        var redBlue = ((left & RedBlue) + (right & RedBlue)) & RedBlue;
        var alphaGreen = (((left >> GreenShift) & RedBlue) + ((right >> GreenShift) & RedBlue)) & RedBlue;
        return redBlue | (alphaGreen << GreenShift);
    }

    /// <summary>Averages corresponding bytes, rounding down.</summary>
    /// <param name="left">The first pixel.</param>
    /// <param name="right">The second pixel.</param>
    /// <returns>The per-channel average.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Average(uint left, uint right) => (left & right) + (((left ^ right) & AverageMask) >> 1);

    /// <summary>Adds green to red and blue, reversing the subtract-green transform.</summary>
    /// <param name="pixels">A row of decoded ARGB pixels.</param>
    internal static void AddGreen(Span<uint> pixels)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var redBlue = Vector128.Create(RedBlue);
            var alphaGreen = Vector128.Create(AlphaGreen);
            var channel = Vector128.Create((uint)ChannelMask);
            for (; index <= pixels.Length - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                var pixel = Vector128.LoadUnsafe(ref pixels[index]);
                var green = (pixel >> GreenShift) & channel;
                var result = (((pixel & redBlue) + (green | (green << RedShift))) & redBlue) | (pixel & alphaGreen);
                result.StoreUnsafe(ref pixels[index]);
            }
        }

        for (; index < pixels.Length; index++)
        {
            var pixel = pixels[index];
            var green = (pixel >> GreenShift) & ChannelMask;
            pixels[index] = (((pixel & RedBlue) + (green | (green << RedShift))) & RedBlue) | (pixel & AlphaGreen);
        }
    }

    /// <summary>Converts a row from numerical ARGB to RGBA byte order in place.</summary>
    /// <param name="pixels">The row of ARGB pixels.</param>
    internal static void ToRedGreenBlueAlpha(Span<uint> pixels)
    {
        var index = 0;
        if (BitConverter.IsLittleEndian && Vector128.IsHardwareAccelerated)
        {
            var alphaGreen = Vector128.Create(AlphaGreen);
            var channel = Vector128.Create((uint)ChannelMask);
            for (; index <= pixels.Length - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                var pixel = Vector128.LoadUnsafe(ref pixels[index]);
                ((pixel & alphaGreen) | ((pixel >> RedShift) & channel) | ((pixel & channel) << RedShift)).StoreUnsafe(ref pixels[index]);
            }
        }

        for (; index < pixels.Length; index++)
        {
            var pixel = pixels[index];
            var redGreenBlueAlpha = (pixel & AlphaGreen) | ((pixel >> RedShift) & ChannelMask) | ((pixel & ChannelMask) << RedShift);
            pixels[index] = NativeWords.Reorder(redGreenBlueAlpha);
        }
    }
}
