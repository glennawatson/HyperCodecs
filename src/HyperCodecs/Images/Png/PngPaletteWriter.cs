// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Writes PNG palette and optional transparency chunks (§11.2.3 and §11.3.2.1).</summary>
internal static class PngPaletteWriter
{
    /// <summary>The maximum number of palette colours.</summary>
    private const int MaxEntries = byte.MaxValue + 1;

    /// <summary>The highest index in an RGBA pixel, occupied by alpha.</summary>
    private const int AlphaOffset = ImageSize.PixelBytes - 1;

    /// <summary>Validates the palette size and selects the smallest legal indexed depth.</summary>
    /// <param name="rgbaPalette">Packed palette entries with straight RGBA8 channels.</param>
    /// <param name="lastIndex">The largest index into the palette.</param>
    /// <returns>The encoded bit depth.</returns>
    internal static int GetDepth(ReadOnlySpan<byte> rgbaPalette, out byte lastIndex)
    {
        const int TwoBitDepth = 1 << (int)PngGrayscaleDepth.Two;
        const int FourBitDepth = 1 << (int)PngGrayscaleDepth.Four;
        ArgumentOutOfRangeException.ThrowIfZero(rgbaPalette.Length, nameof(rgbaPalette));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rgbaPalette.Length, MaxEntries * ImageSize.PixelBytes, nameof(rgbaPalette));
        ArgumentOutOfRangeException.ThrowIfNotEqual(rgbaPalette.Length % ImageSize.PixelBytes, 0, nameof(rgbaPalette));
        var count = rgbaPalette.Length / ImageSize.PixelBytes;
        lastIndex = (byte)(count - 1);
        return count switch
        {
            <= (1 << 1) => 1,
            <= (1 << TwoBitDepth) => TwoBitDepth,
            <= (1 << FourBitDepth) => FourBitDepth,
            _ => PngHeader.ByteBits,
        };
    }

    /// <summary>Appends PLTE and only the tRNS entries needed to describe nonopaque colours.</summary>
    /// <param name="rgbaPalette">The validated packed RGBA8 palette.</param>
    /// <param name="destination">The writer after IHDR.</param>
    /// <param name="cancellationToken">Cancels writes and CRC calculation.</param>
    internal static void Write(ReadOnlySpan<byte> rgbaPalette, ref IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var count = rgbaPalette.Length / ImageSize.PixelBytes;
        Span<byte> rgb = stackalloc byte[MaxEntries * PackedRgbSamples.PixelBytes];
        var colors = rgb[..(count * PackedRgbSamples.PixelBytes)];
        PackedRgbSamples.Copy(rgbaPalette, colors, bgr: false, Vector128.IsHardwareAccelerated);
        PngEncodedChunk.Write(ref destination, PngChunk.Palette, colors, cancellationToken);

        Span<byte> alpha = stackalloc byte[MaxEntries];
        var transparentLength = 0;
        for (var index = 0; index < count; index++)
        {
            var sample = rgbaPalette[(index * ImageSize.PixelBytes) + AlphaOffset];
            alpha[index] = sample;
            if (sample != byte.MaxValue)
            {
                transparentLength = index + 1;
            }
        }

        if (transparentLength != 0)
        {
            PngEncodedChunk.Write(ref destination, PngChunk.Transparency, alpha[..transparentLength], cancellationToken);
        }
    }
}
