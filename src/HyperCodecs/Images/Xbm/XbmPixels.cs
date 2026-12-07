// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Xbm;

/// <summary>Expands low-bit-first XBM data to packed opaque RGBA pixels.</summary>
internal static class XbmPixels
{
    /// <summary>The packed black RGBA pixel in machine byte order.</summary>
    private static readonly uint Black = BitConverter.IsLittleEndian ? 0xFF000000U : 0x000000FFU;

    /// <summary>Gets the bit tested by each lane.</summary>
    private static Vector128<uint> BitMasks => Vector128.Create(0x1U, 0x2U, 0x4U, 0x8U);

    /// <summary>Expands the visible bits of a storage unit without touching row padding.</summary>
    /// <param name="bits">The initializer's bit pattern.</param>
    /// <param name="pixels">The visible pixels, starting at the least significant bit.</param>
    internal static void Expand(int bits, Span<uint> pixels)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            var lanes = Vector128<uint>.Count;
            while (pixels.Length >= lanes)
            {
                var selected = Vector128.Create((uint)bits) & BitMasks;
                var white = Vector128.Equals(selected, Vector128<uint>.Zero);
                (white | Vector128.Create(Black)).CopyTo(pixels);
                bits >>= lanes;
                pixels = pixels[lanes..];
            }
        }

        for (var pixel = 0; pixel < pixels.Length; pixel++)
        {
            pixels[pixel] = (bits & 1) == 0 ? uint.MaxValue : Black;
            bits >>= 1;
        }
    }
}
