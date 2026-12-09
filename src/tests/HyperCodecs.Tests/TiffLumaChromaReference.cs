// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks sample units against the floating-point TIFF Section 21 equations.</summary>
internal static class TiffLumaChromaReference
{
    /// <summary>The luma contribution of red.</summary>
    private const double RedWeight = 0.299;

    /// <summary>The luma contribution of green.</summary>
    private const double GreenWeight = 0.587;

    /// <summary>The luma contribution of blue.</summary>
    private const double BlueWeight = 0.114;

    /// <summary>The neutral blue and red chroma value for eight-bit TIFF.</summary>
    private const int Neutral = 128;

    /// <summary>Checks every expected stored value with a one-code fixed-point rounding tolerance.</summary>
    /// <param name="pixels">The source red-green-blue-alpha raster.</param>
    /// <param name="size">The source dimensions.</param>
    /// <param name="sampling">The sampling-unit dimensions.</param>
    /// <param name="samples">The packed luma-chroma output.</param>
    /// <returns>Whether every unit matches the reference.</returns>
    internal static bool Match(ReadOnlySpan<byte> pixels, ImageSize size, ImageSize sampling, ReadOnlySpan<byte> samples)
    {
        const int ChromaCodes = 2;
        var unitBytes = (sampling.Width * sampling.Height) + ChromaCodes;
        for (var top = 0; top < size.Height; top += sampling.Height)
        {
            for (var left = 0; left < size.Width; left += sampling.Width)
            {
                var pixel = ((top * size.Width) + left) * ImageSize.PixelBytes;
                if (!UnitMatches(pixels[pixel..], size.Width * ImageSize.PixelBytes, sampling, samples[..unitBytes]))
                {
                    return false;
                }

                samples = samples[unitBytes..];
            }
        }

        return samples.IsEmpty;
    }

    /// <summary>Checks the pixel luma codes and averages unquantized chroma from the same rectangle.</summary>
    /// <param name="pixels">The packed source starting at the first pixel in the unit.</param>
    /// <param name="stride">The number of bytes between rows.</param>
    /// <param name="sampling">The geometry of one unit.</param>
    /// <param name="samples">The stored luma and chroma samples.</param>
    /// <returns>Whether the unit agrees with the reference.</returns>
    private static bool UnitMatches(ReadOnlySpan<byte> pixels, int stride, ImageSize sampling, ReadOnlySpan<byte> samples)
    {
        const int Blue = 2;
        const double ChromaDivisor = 2;
        var chromaBlue = 0D;
        var chromaRed = 0D;
        var position = 0;
        for (var y = 0; y < sampling.Height; y++)
        {
            for (var x = 0; x < sampling.Width; x++)
            {
                var source = pixels[((y * stride) + (x * ImageSize.PixelBytes))..];
                var luma = (source[0] * RedWeight) + (source[1] * GreenWeight) + (source[Blue] * BlueWeight);
                if (!Near(luma, samples[position]))
                {
                    return false;
                }

                position++;
                chromaBlue += (source[Blue] - luma) / (ChromaDivisor * (1 - BlueWeight));
                chromaRed += (source[0] - luma) / (ChromaDivisor * (1 - RedWeight));
            }
        }

        return Near((chromaBlue / position) + Neutral, samples[position]) && Near((chromaRed / position) + Neutral, samples[position + 1]);
    }

    /// <summary>Allows one code of fixed-point rounding error after legal byte clipping.</summary>
    /// <param name="reference">The reference conversion result.</param>
    /// <param name="actual">The stored code.</param>
    /// <returns>Whether the result matches the reference to within one code.</returns>
    private static bool Near(double reference, byte actual) =>
        Math.Abs(Math.Clamp(Math.Round(reference, MidpointRounding.AwayFromZero), 0, byte.MaxValue) - actual) <= 1;
}
