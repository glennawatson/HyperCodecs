// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Djvu;

/// <summary>Packs opaque black and white RGBA8 into MSB-first Group 4 input.</summary>
internal static class DjvuBilevelPixels
{
    /// <summary>The number of packed bits in each four-lane group.</summary>
    private const int NibbleBits = 4;

    /// <summary>The input restriction reported for a non-bilevel pixel.</summary>
    private const string BilevelRequired = "DjVu bilevel encoding accepts only opaque black and opaque white pixels.";

    /// <summary>Gets the weight of each four-pixel lane within a mask nibble.</summary>
    private static Vector128<uint> MaskWeights => Vector128.Create(0x08U, 0x04U, 0x02U, 0x01U);

    /// <summary>Packs each row with black bits set and trailing padding clear.</summary>
    /// <param name="pixels">The exact packed RGBA8 raster.</param>
    /// <param name="destination">The packed output, using the minimum byte stride.</param>
    /// <param name="size">The source width and height.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Pack(ReadOnlySpan<byte> pixels, Span<byte> destination, ImageSize size, CancellationToken cancellationToken)
    {
        var words = MemoryMarshal.Cast<byte, uint>(pixels);
        var stride = DjvuCcittGroupFour.GetStride(size.Width);
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PackRow(words.Slice(row * size.Width, size.Width), destination.Slice(row * stride, stride), Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);
        }
    }

    /// <summary>Packs eight-pixel groups and any incomplete final byte using the stated vector widths.</summary>
    /// <param name="pixels">The row's RGBA words.</param>
    /// <param name="destination">The packed row including padding.</param>
    /// <param name="wide">Whether eight-lane vectors may be used.</param>
    /// <param name="narrow">Whether four-lane vectors may be used when eight lanes are not.</param>
    internal static void PackRow(ReadOnlySpan<uint> pixels, Span<byte> destination, bool wide, bool narrow)
    {
        var completeBytes = pixels.Length / DjvuCcittGroupFour.PixelsPerByte;
        var complete = destination[..completeBytes];
        if (wide)
        {
            PackVector256(pixels, complete);
        }
        else
        {
            PackNarrow(pixels, complete, narrow);
        }

        if (completeBytes != destination.Length)
        {
            destination[^1] = PackScalar(pixels[(completeBytes * DjvuCcittGroupFour.PixelsPerByte)..]);
        }
    }

    /// <summary>Validates and packs a full mask byte per eight-lane vector.</summary>
    /// <param name="pixels">The row's RGBA words.</param>
    /// <param name="destination">The complete mask bytes before any scalar tail.</param>
    /// <exception cref="ArgumentException">A pixel is not opaque black or white.</exception>
    private static void PackVector256(ReadOnlySpan<uint> pixels, Span<byte> destination)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        var opaqueBlack = Vector256.Create(DjvuMaskPixels.Black);
        var opaqueWhite = Vector256<uint>.AllBitsSet;
        for (var index = 0; index < destination.Length; index++)
        {
            var block = Vector256.LoadUnsafe(ref first, (nuint)index * (nuint)Vector256<uint>.Count);
            var black = Vector256.Equals(block, opaqueBlack);
            var white = Vector256.Equals(block, opaqueWhite);
            if (!Vector256.EqualsAll(black | white, opaqueWhite))
            {
                throw new ArgumentException(BilevelRequired, nameof(pixels));
            }

            // Lane zero maps to the low mask bit; Group 4 stores the leftmost pixel first.
            destination[index] = FaxByteOrder.Reverse((byte)black.ExtractMostSignificantBits());
        }
    }

    /// <summary>Packs complete bytes on systems without eight-lane vectors.</summary>
    /// <param name="pixels">The row's RGBA words.</param>
    /// <param name="destination">The complete mask bytes before any scalar tail.</param>
    /// <param name="narrow">Whether four-lane vectors may be used.</param>
    private static void PackNarrow(ReadOnlySpan<uint> pixels, Span<byte> destination, bool narrow)
    {
        for (var index = 0; index < destination.Length; index++)
        {
            var block = pixels.Slice(index * DjvuCcittGroupFour.PixelsPerByte, DjvuCcittGroupFour.PixelsPerByte);
            destination[index] = narrow
                ? PackVector(block)
                : PackScalar(block);
        }
    }

    /// <summary>Validates and packs eight full pixels as two four-lane vectors.</summary>
    /// <param name="pixels">The eight consecutive source words.</param>
    /// <returns>The mask bits, leftmost pixel in the high bit.</returns>
    private static byte PackVector(ReadOnlySpan<uint> pixels)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        var upper = PackNibble(Vector128.LoadUnsafe(ref first));
        var lower = PackNibble(Vector128.LoadUnsafe(ref first, (nuint)Vector128<uint>.Count));
        return (byte)((upper << NibbleBits) | lower);
    }

    /// <summary>Validates opaque black and white lanes and recovers one bit per lane.</summary>
    /// <param name="pixels">Four consecutive pixels.</param>
    /// <returns>The packed nibble in its low four bits.</returns>
    /// <exception cref="ArgumentException">A pixel is not opaque black or white.</exception>
    private static uint PackNibble(Vector128<uint> pixels)
    {
        var black = Vector128.Equals(pixels, Vector128.Create(DjvuMaskPixels.Black));
        var white = Vector128.Equals(pixels, Vector128<uint>.AllBitsSet);
        if (!Vector128.EqualsAll(black | white, Vector128<uint>.AllBitsSet))
        {
            throw new ArgumentException(BilevelRequired, nameof(pixels));
        }

        return Vector128.Sum(black & MaskWeights);
    }

    /// <summary>Packs up to eight pixels and leaves low padding bits clear.</summary>
    /// <param name="pixels">The remaining row words.</param>
    /// <returns>The mask byte with black pixels set.</returns>
    /// <exception cref="ArgumentException">A pixel is not opaque black or white.</exception>
    private static byte PackScalar(ReadOnlySpan<uint> pixels)
    {
        var mask = 0;
        foreach (var pixel in pixels)
        {
            if (pixel != uint.MaxValue && pixel != DjvuMaskPixels.Black)
            {
                throw new ArgumentException(BilevelRequired, nameof(pixels));
            }

            mask = (mask << 1) | (pixel == uint.MaxValue ? 0 : 1);
        }

        return (byte)(mask << (DjvuCcittGroupFour.PixelsPerByte - pixels.Length));
    }
}
