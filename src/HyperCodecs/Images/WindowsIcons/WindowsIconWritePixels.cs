// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>Converts straight RGBA scanlines to the two pixel planes of a Windows icon.</summary>
internal static class WindowsIconWritePixels
{
    /// <summary>The red byte in BGRA and the blue byte in RGBA.</summary>
    private const int RedBlueOffset = 2;

    /// <summary>The alpha byte in both layouts.</summary>
    private const int AlphaOffset = 3;

    /// <summary>Swaps red and blue and writes alpha-zero pixels as transparent black.</summary>
    /// <param name="source">A packed source scanline in RGBA order.</param>
    /// <param name="destination">Storage for the same scanline in BGRA order.</param>
    internal static void WriteColor(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var offset = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            offset = WriteColorBlocks(source, destination);
        }

        for (; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            var alpha = source[offset + AlphaOffset];
            if (alpha == 0)
            {
                destination.Slice(offset, ImageSize.PixelBytes).Clear();
                continue;
            }

            destination[offset] = source[offset + RedBlueOffset];
            destination[offset + 1] = source[offset + 1];
            destination[offset + RedBlueOffset] = source[offset];
            destination[offset + AlphaOffset] = alpha;
        }
    }

    /// <summary>Marks fully transparent pixels from the high bit of each byte, leaving all padding zero.</summary>
    /// <param name="source">A packed source scanline in RGBA order.</param>
    /// <param name="mask">The double word-aligned mask scanline.</param>
    internal static void WriteMask(ReadOnlySpan<byte> source, Span<byte> mask)
    {
        const int HighBit = 0x80;
        const int BitsPerByte = WindowsIconBitmapLayout.BitsPerByte;
        mask.Clear();
        var width = source.Length / ImageSize.PixelBytes;
        for (var x = 0; x < width; x++)
        {
            if (source[(x * ImageSize.PixelBytes) + AlphaOffset] != 0)
            {
                continue;
            }

            // Legacy rendering applies (screen AND mask) XOR colour, so the corresponding BGRA sample is zero.
            mask[x / BitsPerByte] |= (byte)(HighBit >> (x % BitsPerByte));
        }
    }

    /// <summary>Writes full SIMD blocks of BGRA pixels, masking the entire word when its alpha is zero.</summary>
    /// <param name="source">A packed source scanline in RGBA order.</param>
    /// <param name="destination">Storage for the same scanline in BGRA order.</param>
    /// <returns>The number of source bytes that the SIMD loop consumed.</returns>
    private static int WriteColorBlocks(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var output = ref MemoryMarshal.GetReference(destination);
        var offset = 0;
        for (; offset <= source.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
        {
            var redGreenBlueAlpha = Vector128.LoadUnsafe(in input, (nuint)offset);
            var alpha = (redGreenBlueAlpha & WindowsIconBitmap.AlphaMask).AsUInt32();
            var transparent = Vector128.Equals(alpha, Vector128<uint>.Zero).AsByte();
            var blueGreenRedAlpha = Vector128.Shuffle(redGreenBlueAlpha, WindowsIconBitmap.RedBlueIndices);
            (blueGreenRedAlpha & ~transparent).StoreUnsafe(ref output, (nuint)offset);
        }

        return offset;
    }
}
