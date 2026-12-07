// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Converts between packed RGBA and little-endian ARGB without changing alpha.</summary>
internal static class EmfPlusPixelOrder
{
    /// <summary>The byte offset of blue in RGBA, or red in BGRA.</summary>
    private const int ThirdChannel = 2;

    /// <summary>The byte offset of alpha in both layouts.</summary>
    private const int AlphaChannel = 3;

    /// <summary>The byte shuffle that exchanges the red and blue channels of each pixel.</summary>
    private static readonly Vector128<byte> ChannelOrder = Vector128.Create(
        (byte)0x02,
        0x01,
        0x00,
        0x03,
        0x06,
        0x05,
        0x04,
        0x07,
        0x0A,
        0x09,
        0x08,
        0x0B,
        0x0E,
        0x0D,
        0x0C,
        0x0F);

    /// <summary>Swaps red and blue in each complete pixel.</summary>
    /// <param name="source">The RGBA or BGRA pixels.</param>
    /// <param name="destination">The separate output span, at least as long as the source.</param>
    internal static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            while (source.Length >= Vector128<byte>.Count)
            {
                var block = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                Vector128.Shuffle(block, ChannelOrder).StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[Vector128<byte>.Count..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            SwapPixel(source, offset, destination, offset);
        }
    }

    /// <summary>Copies one pixel with its red and blue byte positions exchanged.</summary>
    /// <param name="source">The row containing the source pixel.</param>
    /// <param name="sourceOffset">The byte offset of the source pixel.</param>
    /// <param name="destination">The separate destination row.</param>
    /// <param name="destinationOffset">The byte offset of the destination pixel.</param>
    internal static void SwapPixel(ReadOnlySpan<byte> source, int sourceOffset, Span<byte> destination, int destinationOffset)
    {
        destination[destinationOffset] = source[sourceOffset + ThirdChannel];
        destination[destinationOffset + 1] = source[sourceOffset + 1];
        destination[destinationOffset + ThirdChannel] = source[sourceOffset];
        destination[destinationOffset + AlphaChannel] = source[sourceOffset + AlphaChannel];
    }
}
