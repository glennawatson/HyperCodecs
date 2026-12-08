// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Xbm;

namespace HyperCodecs.Tests;

/// <summary>Checks that every vector width packs black and white pixels into the same XBM bits.</summary>
public sealed class XbmPackTests
{
    /// <summary>The number of pixels, which ends in an incomplete group.</summary>
    private const int PixelCount = 19;

    /// <summary>The number of packed bytes for the pixels.</summary>
    private const int PackedBytes = 3;

    /// <summary>Packs a pattern of dark, bright and borderline pixels.</summary>
    /// <param name="wide">Whether eight pixels are classified at once.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FromRedGreenBlueAlpha_MixedPixels_PacksLowBitFirst(bool wide)
    {
        const int Dark = 0x7F;
        const int Bright = 0x80;
        var pixels = new byte[PixelCount * ImageSize.PixelBytes];
        for (var index = 0; index < PixelCount; index++)
        {
            // Alternate pairs of black and white pixels, with every third pixel just either side of the threshold.
            var value = (index & 0x02) == 0 ? (byte)0 : byte.MaxValue;
            pixels[index * ImageSize.PixelBytes] = value;
            pixels[(index * ImageSize.PixelBytes) + 1] = value;
            pixels[(index * ImageSize.PixelBytes) + 0x02] = value;
            pixels[(index * ImageSize.PixelBytes) + 0x03] = byte.MaxValue;
        }

        pixels[0] = Dark;
        pixels[1] = Dark;
        pixels[2] = Dark;
        pixels[ImageSize.PixelBytes] = Bright;
        pixels[ImageSize.PixelBytes + 0x01] = Bright;
        pixels[ImageSize.PixelBytes + 0x02] = Bright;
        var packed = new byte[PackedBytes];
        XbmPack.FromRedGreenBlueAlpha(pixels, packed, wide);

        var expected = new byte[PackedBytes];
        for (var index = 0; index < PixelCount; index++)
        {
            var sum = pixels[index * ImageSize.PixelBytes] + pixels[(index * ImageSize.PixelBytes) + 1] + pixels[(index * ImageSize.PixelBytes) + 0x02];
            if (sum < 0x180)
            {
                expected[index / XbmPack.ByteBits] |= (byte)(1 << (index % XbmPack.ByteBits));
            }
        }

        await Assert.That(packed.AsSpan().SequenceEqual(expected)).IsTrue();
    }
}
