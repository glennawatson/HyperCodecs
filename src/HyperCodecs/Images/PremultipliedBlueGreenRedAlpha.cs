// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Converts top-down page renderer pixels to straight RGBA8.</summary>
internal static class PremultipliedBlueGreenRedAlpha
{
    /// <summary>The position of the red byte in a BGRA pixel.</summary>
    private const int BlueInRedGreenBlueAlpha = 2;

    /// <summary>The position of the alpha byte in either layout.</summary>
    private const int Alpha = 3;

    /// <summary>The number of bits per sample.</summary>
    private const int SampleBits = 8;

    /// <summary>The red bit offset in a little-endian BGRA pixel.</summary>
    private const int RedInBlueGreenRedAlpha = BlueInRedGreenBlueAlpha * SampleBits;

    /// <summary>The alpha bit offset in a little-endian BGRA or RGBA pixel.</summary>
    private const int AlphaShift = Alpha * SampleBits;

    /// <summary>Isolates the alpha channels of four pixels.</summary>
    private static readonly Vector128<byte> AlphaMask =
        Vector128.Create((byte)0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue);

    /// <summary>Converts scanline blocks, swizzling opaque samples and clearing transparent ones without division.</summary>
    /// <param name="source">The complete source pixels before row padding.</param>
    /// <param name="destination">The packed, straight-alpha destination. May be the same span as the source.</param>
    /// <param name="vectorize">Whether SIMD is available.</param>
    internal static void ConvertRow(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize && BitConverter.IsLittleEndian)
        {
            var width = Vector128<byte>.Count;
            while (source.Length >= width)
            {
                var block = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var alpha = block & AlphaMask;
                var converted = alpha == AlphaMask
                    ? Vector128.Shuffle(block, PackedRedGreenBlueAlphaSamples.RedBlueSwap)
                    : ConvertMixedBlock(block, alpha);
                converted.StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[width..];
                destination = destination[width..];
            }
        }

        ConvertScalars(source, destination);
    }

    /// <summary>Recovers four straight pixels, retaining the exact integer rounding of PNG (2003) §12.4.</summary>
    /// <param name="block">Four input BGRA pixels.</param>
    /// <param name="alpha">The isolated source alpha bytes.</param>
    /// <returns>The four straight RGBA pixels.</returns>
    private static Vector128<byte> ConvertMixedBlock(Vector128<byte> block, Vector128<byte> alpha)
    {
        if (alpha == Vector128<byte>.Zero)
        {
            return alpha;
        }

        var pixels = block.AsUInt32();
        var opacity = alpha.AsUInt32() >>> AlphaShift;
        var midpoint = opacity >>> 1;
        var divisor = Vector128.ConvertToSingle(Vector128.Max(opacity, Vector128.Create(1U)).AsInt32());
        var red = RecoverSamples(pixels >>> RedInBlueGreenRedAlpha, midpoint, divisor);
        var green = RecoverSamples(pixels >>> SampleBits, midpoint, divisor);
        var blue = RecoverSamples(pixels, midpoint, divisor);
        var redGreenBlueAlpha = red | (green << SampleBits) | (blue << RedInBlueGreenRedAlpha) | alpha.AsUInt32();
        return (redGreenBlueAlpha & ~Vector128.Equals(opacity, Vector128<uint>.Zero)).AsByte();
    }

    /// <summary>Unpremultiplies the low sample of each lane and clamps out-of-range input.</summary>
    /// <param name="pixels">The shifted pixels, with the sample in the low eight bits.</param>
    /// <param name="midpoint">Half the original alpha, rounded down.</param>
    /// <param name="divisor">The nonzero alpha divisors.</param>
    /// <returns>The recovered sample in the low byte of each lane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RecoverSamples(Vector128<uint> pixels, Vector128<uint> midpoint, Vector128<float> divisor)
    {
        var maximum = Vector128.Create((uint)byte.MaxValue);

        // Below 255 a noninteger quotient is at least 1/255 from an integer, well above a float's rounding error.
        var quotient = Vector128.ConvertToInt32Native(Vector128.ConvertToSingle((((pixels & maximum) * maximum) + midpoint).AsInt32()) / divisor).AsUInt32();
        return Vector128.Min(quotient, maximum);
    }

    /// <summary>Converts any mix of transparent, opaque and partially opaque samples.</summary>
    /// <param name="source">The premultiplied BGRA pixels.</param>
    /// <param name="destination">The destination beginning at the same pixel in RGBA order.</param>
    private static void ConvertScalars(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            var alpha = source[offset + Alpha];
            destination[offset + Alpha] = alpha;
            if (alpha == 0)
            {
                destination.Slice(offset, Alpha).Clear();
                continue;
            }

            var blue = source[offset];
            destination[offset] = (byte)PackedRedGreenBlueAlphaSamples.Unpremultiply(source[offset + BlueInRedGreenBlueAlpha], alpha);
            destination[offset + 1] = (byte)PackedRedGreenBlueAlphaSamples.Unpremultiply(source[offset + 1], alpha);
            destination[offset + BlueInRedGreenBlueAlpha] = (byte)PackedRedGreenBlueAlphaSamples.Unpremultiply(blue, alpha);
        }
    }
}
