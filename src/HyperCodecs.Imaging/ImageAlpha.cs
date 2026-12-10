// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Converts runs of four-byte RGBA pixels between straight and premultiplied alpha, for buffers the caller owns.</summary>
public static class ImageAlpha
{
    /// <summary>Multiplies each colour channel by its pixel's alpha, rounding to nearest. Alpha is unchanged.</summary>
    /// <param name="source">The straight pixels, a whole number of pixels.</param>
    /// <param name="destination">The premultiplied pixels, the same length. It may be the source itself.</param>
    /// <exception cref="ArgumentException">The lengths differ, or are not a whole number of pixels.</exception>
    public static void Premultiply(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        Check(source, destination);
        PremultipliedAlpha.Premultiply(source, destination);
    }

    /// <summary>
    /// Multiplies each colour channel by its pixel's alpha and swaps the first and third bytes, in one pass: straight RGBA becomes
    /// premultiplied BGRA, the layout most renderers and frame buffers take. Rounding matches <see cref="Premultiply"/>.
    /// </summary>
    /// <param name="source">The straight pixels, a whole number of pixels.</param>
    /// <param name="destination">The premultiplied, swapped pixels, the same length. It may be the source itself.</param>
    /// <exception cref="ArgumentException">The lengths differ, or are not a whole number of pixels.</exception>
    public static void PremultiplySwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        Check(source, destination);
        PremultipliedAlpha.Premultiply<SwappedRedBlue>(source, destination, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);
    }

    /// <summary>Divides each colour channel by its pixel's alpha, rounding to nearest. Fully transparent pixels become zero.</summary>
    /// <param name="source">The premultiplied pixels, a whole number of pixels.</param>
    /// <param name="destination">The straight pixels, the same length. It may be the source itself.</param>
    /// <exception cref="ArgumentException">The lengths differ, or are not a whole number of pixels.</exception>
    public static void Unpremultiply(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        Check(source, destination);
        PremultipliedAlpha.Unpremultiply(source, destination);
    }

    /// <summary>Checks the buffers before the unchecked loops run.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <exception cref="ArgumentException">The lengths differ, or are not a whole number of pixels.</exception>
    private static void Check(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (source.Length % FramePixel.Bytes != 0)
        {
            throw new ArgumentException("The source must hold whole four-byte pixels.", nameof(source));
        }

        if (destination.Length != source.Length)
        {
            throw new ArgumentException("The destination must be the same length as the source.", nameof(destination));
        }
    }
}
