// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>The bit masks in a stored pixel word.</summary>
/// <param name="Red">The red channel bits.</param>
/// <param name="Green">The green channel bits.</param>
/// <param name="Blue">The blue channel bits.</param>
/// <param name="Alpha">The alpha channel bits, or zero when absent.</param>
internal readonly record struct WindowsIconChannelsMasks(uint Red, uint Green, uint Blue, uint Alpha)
{
    /// <summary>Writes the pixel as straight-alpha RGBA8.</summary>
    /// <param name="word">The packed pixel.</param>
    /// <param name="pixel">The output pixel.</param>
    internal void Write(uint word, Span<byte> pixel)
    {
        const int BlueIndex = 2;
        const int AlphaIndex = 3;
        pixel[0] = Scale(word, Red);
        pixel[1] = Scale(word, Green);
        pixel[BlueIndex] = Scale(word, Blue);
        pixel[AlphaIndex] = Alpha == 0 ? byte.MaxValue : Scale(word, Alpha);
    }

    /// <summary>Scales a contiguous sample to the full byte range with rounding.</summary>
    /// <param name="word">The packed pixel.</param>
    /// <param name="mask">The nonzero channel mask.</param>
    /// <returns>The byte-sized sample.</returns>
    private static byte Scale(uint word, uint mask)
    {
        var shift = BitOperations.TrailingZeroCount(mask);
        var maximum = mask >> shift;
        var sample = (ulong)((word & mask) >> shift) * byte.MaxValue;
        return (byte)((sample + (maximum >> 1)) / maximum);
    }
}
