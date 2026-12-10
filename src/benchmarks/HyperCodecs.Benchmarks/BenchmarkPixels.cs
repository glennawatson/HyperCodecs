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
}
