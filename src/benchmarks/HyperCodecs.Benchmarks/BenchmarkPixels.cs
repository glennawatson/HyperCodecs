// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Makes repeatable pixel data for the imaging benchmarks.</summary>
internal static class BenchmarkPixels
{
    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>Makes random premultiplied RGBA pixels, each colour no greater than its alpha.</summary>
    /// <param name="size">The size.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The pixels.</returns>
    internal static byte[] Premultiplied(ImageSize size, int seed)
    {
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(seed).NextBytes(pixels);
        for (var at = 0; at < pixels.Length; at += AlphaIndex + 1)
        {
            for (var channel = 0; channel < AlphaIndex; channel++)
            {
                pixels[at + channel] = Math.Min(pixels[at + channel], pixels[at + AlphaIndex]);
            }
        }

        return pixels;
    }

    /// <summary>
    /// Makes opaque pixels that change smoothly like a photograph: red across, green down and blue along the diagonal, with a little
    /// grain. Operations whose cost depends on how many distinct colours an image has see their usual case here, not their worst.
    /// </summary>
    /// <param name="size">The size.</param>
    /// <param name="seed">The seed for the grain.</param>
    /// <returns>The pixels.</returns>
    internal static byte[] Smooth(ImageSize size, int seed)
    {
        const int Grain = 8;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var grain = new byte[size.Width * size.Height];
        new SeededRandom(seed).NextBytes(grain);
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var pixel = (y * size.Width) + x;
                var noise = (grain[pixel] % Grain) - (Grain >> 1);
                var at = pixel * (AlphaIndex + 1);
                pixels[at] = Channel((x * byte.MaxValue / size.Width) + noise);
                pixels[at + 1] = Channel((y * byte.MaxValue / size.Height) + noise);
                pixels[at + AlphaIndex - 1] = Channel(((x + y) * byte.MaxValue / (size.Width + size.Height)) + noise);
                pixels[at + AlphaIndex] = byte.MaxValue;
            }
        }

        return pixels;
    }

    /// <summary>Clamps a channel value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The channel.</returns>
    private static byte Channel(int value) => (byte)Math.Clamp(value, 0, byte.MaxValue);
}
