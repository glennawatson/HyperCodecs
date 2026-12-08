// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Xbm;

/// <summary>Thresholds RGB brightness and packs opaque black and white into XBM bit order.</summary>
internal static class XbmPack
{
    /// <summary>The number of pixels in a packed byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The first RGB sum treated as white.</summary>
    private const int WhiteSum = 384;

    /// <summary>The offset of blue in RGBA8.</summary>
    private const int BlueOffset = 2;

    /// <summary>Writes each black pixel into the corresponding low-first bit.</summary>
    /// <param name="pixels">The RGBA8 pixels, possibly ending in an incomplete group.</param>
    /// <param name="packed">Receives the packed bytes with zero padding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void FromRedGreenBlueAlpha(ReadOnlySpan<byte> pixels, Span<byte> packed) =>
        FromRedGreenBlueAlpha(pixels, packed, Vector256.IsHardwareAccelerated);

    /// <summary>Writes each black pixel into the corresponding low-first bit with a chosen vector width.</summary>
    /// <param name="pixels">The RGBA8 pixels, possibly ending in an incomplete group.</param>
    /// <param name="packed">Receives the packed bytes with zero padding.</param>
    /// <param name="wide">Whether to classify eight pixels at once instead of two groups of four.</param>
    internal static void FromRedGreenBlueAlpha(ReadOnlySpan<byte> pixels, Span<byte> packed, bool wide)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            var words = MemoryMarshal.Cast<byte, uint>(pixels);
            var groups = wide ? PackWide(words, packed) : PackNarrow(words, packed);
            pixels = pixels[(groups * ByteBits * ImageSize.PixelBytes)..];
            packed = packed[groups..];
        }

        if (!packed.IsEmpty)
        {
            PackScalar(pixels, packed);
        }
    }

    /// <summary>Classifies eight pixels at once on hardware with 256-bit vectors.</summary>
    /// <param name="pixels">The little-endian 32-bit RGBA pixels.</param>
    /// <param name="packed">Receives the full packed bytes.</param>
    /// <returns>The number of complete bytes written.</returns>
    private static int PackWide(ReadOnlySpan<uint> pixels, Span<byte> packed)
    {
        var groups = pixels.Length / ByteBits;
        ref var first = ref MemoryMarshal.GetReference(pixels);
        var channelMask = Vector256.Create((uint)byte.MaxValue);
        var threshold = Vector256.Create(WhiteSum);
        for (var group = 0; group < groups; group++)
        {
            var input = Vector256.LoadUnsafe(ref first, (nuint)(group * ByteBits));
            var red = input & channelMask;
            var green = (input >>> ByteBits) & channelMask;
            var blue = (input >>> (ByteBits + ByteBits)) & channelMask;

            // The sum fits in a signed lane, so AVX2 can compare it without biasing unsigned values.
            packed[group] = (byte)Vector256.LessThan((red + green + blue).AsInt32(), threshold).ExtractMostSignificantBits();
        }

        return groups;
    }

    /// <summary>Classifies two groups of four pixels on 128-bit SIMD hardware.</summary>
    /// <param name="pixels">The little-endian 32-bit RGBA pixels.</param>
    /// <param name="packed">Receives the full packed bytes.</param>
    /// <returns>The number of complete bytes written.</returns>
    private static int PackNarrow(ReadOnlySpan<uint> pixels, Span<byte> packed)
    {
        var groups = pixels.Length / ByteBits;
        ref var first = ref MemoryMarshal.GetReference(pixels);
        var lanes = Vector128<uint>.Count;
        for (var group = 0; group < groups; group++)
        {
            var offset = group * ByteBits;
            var low = ToBlackMask(Vector128.LoadUnsafe(ref first, (nuint)offset));
            var high = ToBlackMask(Vector128.LoadUnsafe(ref first, (nuint)(offset + lanes)));
            packed[group] = (byte)(low | (high << lanes));
        }

        return groups;
    }

    /// <summary>Returns a low-first bit for each vector lane below the threshold.</summary>
    /// <param name="pixels">The little-endian RGBA pixels.</param>
    /// <returns>The packed classification mask.</returns>
    private static uint ToBlackMask(Vector128<uint> pixels)
    {
        var channelMask = Vector128.Create((uint)byte.MaxValue);
        var red = pixels & channelMask;
        var green = Vector128.ShiftRightLogical(pixels, ByteBits) & channelMask;
        var blue = Vector128.ShiftRightLogical(pixels, ByteBits + ByteBits) & channelMask;
        return Vector128.LessThan((red + green + blue).AsInt32(), Vector128.Create(WhiteSum)).ExtractMostSignificantBits();
    }

    /// <summary>Classifies pixels without intrinsics and leaves missing pixels clear.</summary>
    /// <param name="pixels">The RGBA8 pixels.</param>
    /// <param name="packed">Receives the packed bytes.</param>
    private static void PackScalar(ReadOnlySpan<byte> pixels, Span<byte> packed)
    {
        for (var index = 0; index < packed.Length; index++)
        {
            var count = Math.Min(ByteBits, pixels.Length / ImageSize.PixelBytes);
            var bits = 0;
            for (var bit = 0; bit < count; bit++)
            {
                var sum = pixels[0] + pixels[1] + pixels[BlueOffset];
                bits |= (sum < WhiteSum ? 1 : 0) << bit;
                pixels = pixels[ImageSize.PixelBytes..];
            }

            packed[index] = (byte)bits;
        }
    }
}
