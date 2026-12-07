// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Dds;

/// <summary>Converts the DDS DX10 and legacy DXT2/DXT4 alpha conventions to straight RGBA.</summary>
internal static class DdsAlpha
{
    /// <summary>Sets the alpha byte of each pixel in a four-pixel vector.</summary>
    private static readonly Vector128<byte> Opaque =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Applies the declared opacity convention to the decoded level.</summary>
    /// <param name="pixels">The packed RGBA level.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="mode">The source opacity convention.</param>
    /// <param name="cancellationToken">Cancels between scanlines.</param>
    internal static void Apply(Span<byte> pixels, ImageSize size, DdsAlphaMode mode, CancellationToken cancellationToken)
    {
        if (mode is not (DdsAlphaMode.Premultiplied or DdsAlphaMode.Opaque))
        {
            return;
        }

        var rowBytes = size.Width * ImageSize.PixelBytes;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (mode == DdsAlphaMode.Opaque)
            {
                MakeOpaque(pixels[..rowBytes]);
            }
            else
            {
                RemovePremultiplication(pixels[..rowBytes]);
            }

            pixels = pixels[rowBytes..];
        }
    }

    /// <summary>Overrides the stored alpha samples with full opacity.</summary>
    /// <param name="row">A packed RGBA row.</param>
    private static void MakeOpaque(Span<byte> row)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            var vectors = MemoryMarshal.Cast<byte, Vector128<byte>>(row);
            foreach (ref var vector in vectors)
            {
                vector |= Opaque;
            }

            row = row[(vectors.Length * Vector128<byte>.Count)..];
        }

        for (var index = ImageSize.PixelBytes - 1; index < row.Length; index += ImageSize.PixelBytes)
        {
            row[index] = byte.MaxValue;
        }
    }

    /// <summary>Converts stored premultiplied colour values to straight colour.</summary>
    /// <param name="row">A packed RGBA row.</param>
    private static void RemovePremultiplication(Span<byte> row)
    {
        const int alphaIndex = ImageSize.PixelBytes - 1;
        for (var pixel = 0; pixel < row.Length; pixel += ImageSize.PixelBytes)
        {
            var alpha = row[pixel + alphaIndex];
            if (alpha == byte.MaxValue)
            {
                continue;
            }

            for (var channel = 0; channel < alphaIndex; channel++)
            {
                ref var value = ref row[pixel + channel];
                value = alpha == 0 ? (byte)0 : (byte)Math.Min(byte.MaxValue, ((value * byte.MaxValue) + (alpha >> 1)) / alpha);
            }
        }
    }
}
