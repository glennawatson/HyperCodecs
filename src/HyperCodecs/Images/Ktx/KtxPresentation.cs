// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Ktx;

/// <summary>Applies KTX's row orientation, alpha mode, and channel mapping.</summary>
internal static class KtxPresentation
{
    /// <summary>The byte offset of the blue channel.</summary>
    private const int Blue = 2;

    /// <summary>The byte offset of the alpha channel.</summary>
    private const int Alpha = 3;

    /// <summary>The specified bits per byte for this layout.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Applies horizontal direction, alpha, and channel transforms to a scanline.</summary>
    /// <param name="row">A packed RGBA8 scanline.</param>
    /// <param name="transform">The metadata transform.</param>
    internal static void Transform(Span<byte> row, KtxTransform transform)
    {
        if (transform.FlipX)
        {
            ReversePixels(MemoryMarshal.Cast<byte, uint>(row));
        }

        if (transform.AlphaMode == KtxAlphaMode.Srgb)
        {
            UnpremultiplySrgb(row);
        }
        else if (transform.AlphaMode == KtxAlphaMode.Linear)
        {
            Unpremultiply(row);
        }

        if (transform.Swizzle != KtxTransform.RedGreenBlueAlpha)
        {
            Swizzle(row, transform.Swizzle);
        }
    }

    /// <summary>Reverses the pixel order with SIMD for pairs of vectors and a scalar center.</summary>
    /// <param name="pixels">The writable scanline as packed four-byte pixels.</param>
    private static void ReversePixels(Span<uint> pixels)
    {
        var width = Vector128<uint>.Count;
        if (Vector128.IsHardwareAccelerated)
        {
            while (pixels.Length >= width * sizeof(ushort))
            {
                var first = pixels[..width];
                var last = pixels[^width..];
                var left = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(first));
                var right = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(last));
                VectorReverse.Pixels(right).StoreUnsafe(ref MemoryMarshal.GetReference(first));
                VectorReverse.Pixels(left).StoreUnsafe(ref MemoryMarshal.GetReference(last));
                pixels = pixels[width..^width];
            }
        }

        pixels.Reverse();
    }

    /// <summary>Restores straight byte samples from their premultiplied forms.</summary>
    /// <param name="row">The packed premultiplied samples.</param>
    private static void Unpremultiply(Span<byte> row)
    {
        for (var offset = 0; offset < row.Length; offset += ImageSize.PixelBytes)
        {
            var alpha = row[offset + Alpha];
            if (alpha == 0)
            {
                row.Slice(offset, Alpha).Clear();
            }
            else if (alpha != byte.MaxValue)
            {
                row[offset] = (byte)PackedRedGreenBlueAlphaSamples.Unpremultiply(row[offset], alpha);
                row[offset + 1] = (byte)PackedRedGreenBlueAlphaSamples.Unpremultiply(row[offset + 1], alpha);
                row[offset + Blue] = (byte)PackedRedGreenBlueAlphaSamples.Unpremultiply(row[offset + Blue], alpha);
            }
        }
    }

    /// <summary>Restores sRGB samples by removing the opacity in linear light.</summary>
    /// <param name="row">The sRGB-encoded scanline.</param>
    private static void UnpremultiplySrgb(Span<byte> row)
    {
        var linear = ImageAreaSrgb.Straight;
        for (var offset = 0; offset < row.Length; offset += ImageSize.PixelBytes)
        {
            var alpha = row[offset + Alpha];
            if (alpha == 0)
            {
                row.Slice(offset, Alpha).Clear();
            }
            else if (alpha != byte.MaxValue)
            {
                var inverseAlpha = byte.MaxValue / ((double)ImageAreaSrgb.LinearMaximum * alpha);
                row[offset] = IccSrgbTransfer.Encode(linear[row[offset]] * inverseAlpha);
                row[offset + 1] = IccSrgbTransfer.Encode(linear[row[offset + 1]] * inverseAlpha);
                row[offset + Blue] = IccSrgbTransfer.Encode(linear[row[offset + Blue]] * inverseAlpha);
            }
        }
    }

    /// <summary>Permutes or replaces samples using KTXswizzle's channel selectors.</summary>
    /// <param name="row">The packed RGBA samples.</param>
    /// <param name="selectors">The four validated selector bytes.</param>
    private static void Swizzle(Span<byte> row, uint selectors)
    {
        var indices = BuildSwizzleIndices(selectors);
        for (var offset = 0; offset < row.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = row.Slice(offset, ImageSize.PixelBytes);
            var values = (uint)pixel[0] | ((uint)pixel[1] << BitsPerByte) | ((uint)pixel[Blue] << (Blue * BitsPerByte)) | ((uint)pixel[Alpha] << (Alpha * BitsPerByte));
            pixel[0] = ReadSwizzle(values, (byte)indices);
            pixel[1] = ReadSwizzle(values, (byte)(indices >> BitsPerByte));
            pixel[Blue] = ReadSwizzle(values, (byte)(indices >> (Blue * BitsPerByte)));
            pixel[Alpha] = ReadSwizzle(values, (byte)(indices >> (Alpha * BitsPerByte)));
        }
    }

    /// <summary>Converts ASCII selectors to byte shifts and constants.</summary>
    /// <param name="selectors">The four validated channel selectors.</param>
    /// <returns>The packed byte-shift codes.</returns>
    private static uint BuildSwizzleIndices(uint selectors)
    {
        uint indices = 0;
        for (var shift = 0; shift < sizeof(uint) * BitsPerByte; shift += BitsPerByte)
        {
            var channel = "rgba01"u8.IndexOf((byte)(selectors >> shift));
            var code = channel switch
            {
                < ImageSize.PixelBytes => channel * BitsPerByte,
                ImageSize.PixelBytes => byte.MaxValue,
                _ => byte.MaxValue - 1,
            };
            indices |= (uint)code << shift;
        }

        return indices;
    }

    /// <summary>Selects a sample or constant from an RGBA pixel.</summary>
    /// <param name="pixel">The four packed samples.</param>
    /// <param name="index">The shift or constant code.</param>
    /// <returns>The selected sample.</returns>
    private static byte ReadSwizzle(uint pixel, byte index) => index switch
    {
        byte.MaxValue => 0,
        byte.MaxValue - 1 => byte.MaxValue,
        _ => (byte)(pixel >> index),
    };
}
