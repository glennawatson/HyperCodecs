// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tga;

/// <summary>Converts contiguous byte-aligned BGR and BGRA samples with a vector shuffle.</summary>
internal static class TgaBlueGreenRed
{
    /// <summary>The vector byte selector that produces zero.</summary>
    private const byte Zero = byte.MaxValue;

    /// <summary>The number of bytes in one BGR sample.</summary>
    private const int BlueGreenRedBytes = 3;

    /// <summary>The number of pixels written by a vector shuffle.</summary>
    private const int PixelsPerVector = 4;

    /// <summary>The blue sample offset in an RGBA pixel and red sample offset in a BGRA pixel.</summary>
    private const int RedBlueOffset = 2;

    /// <summary>The alpha sample offset in both layouts.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The 24-bit source indices in RGBA order.</summary>
    private static readonly Vector128<byte> BlueGreenRedIndices =
        Vector128.Create((byte)0x02, 0x01, 0x00, Zero, 0x05, 0x04, 0x03, Zero, 0x08, 0x07, 0x06, Zero, 0x0B, 0x0A, 0x09, Zero);

    /// <summary>The bit mask for the alpha component of each pixel.</summary>
    private static readonly Vector128<byte> OpaqueAlpha =
        Vector128.Create((byte)0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue);

    /// <summary>Converts complete vectors without reading beyond the current raster segment.</summary>
    /// <param name="source">The contiguous stored samples.</param>
    /// <param name="destination">The output pixels in the same order.</param>
    /// <param name="pixelBytes">Bytes per BGR or BGRA sample.</param>
    /// <param name="hasAlpha">Whether the fourth byte holds straight alpha.</param>
    /// <returns>The number of pixels converted, excluding the scalar tail.</returns>
    internal static int Write(ReadOnlySpan<byte> source, Span<uint> destination, int pixelBytes, bool hasAlpha)
    {
        if (!Vector128.IsHardwareAccelerated)
        {
            return 0;
        }

        var indices = pixelBytes == BlueGreenRedBytes ? BlueGreenRedIndices : PackedRedGreenBlueAlphaSamples.RedBlueSwap;
        var alpha = hasAlpha ? Vector128<byte>.Zero : OpaqueAlpha;
        var stride = pixelBytes * PixelsPerVector;
        var pixels = destination.Length;
        while (source.Length >= Vector128<byte>.Count)
        {
            var samples = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
            var redGreenBlueAlpha = Vector128.Shuffle(samples, indices) | alpha;
            redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(MemoryMarshal.AsBytes(destination)));
            source = source[stride..];
            destination = destination[PixelsPerVector..];
        }

        return pixels - destination.Length;
    }

    /// <summary>Swaps the red and blue bytes without changing the other components.</summary>
    /// <param name="source">The input RGBA samples.</param>
    /// <param name="destination">The output BGRA samples. This may be the same span as the input.</param>
    internal static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        // The BGRA-to-RGBA shuffle is its own inverse.
        var shuffledBytes = source.Length >= Vector128<byte>.Count
            ? Write(source, MemoryMarshal.Cast<byte, uint>(destination), ImageSize.PixelBytes, hasAlpha: true) * ImageSize.PixelBytes
            : 0;
        for (var index = shuffledBytes; index < source.Length; index += ImageSize.PixelBytes)
        {
            var red = source[index];
            destination[index] = source[index + RedBlueOffset];
            destination[index + 1] = source[index + 1];
            destination[index + RedBlueOffset] = red;
            destination[index + AlphaOffset] = source[index + AlphaOffset];
        }
    }
}
