// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes a top-down V4 bitmap with explicit straight-alpha bitfields.</summary>
internal static class BmpEncoder
{
    /// <summary>The number of bytes preceding the first pixel.</summary>
    internal const int HeaderLength = BmpFileHeader.Length + BmpHeader.V4Length;

    /// <summary>The largest pixel span requested from the caller's writer.</summary>
    private const int MaximumChunkBytes = 16_384;

    /// <summary>The red bits of a little-endian BGRA pixel.</summary>
    private const uint RedMask = 0x00FF0000;

    /// <summary>The green bits of a little-endian BGRA pixel.</summary>
    private const uint GreenMask = 0x0000FF00;

    /// <summary>The blue bits of a little-endian BGRA pixel.</summary>
    private const uint BlueMask = 0x000000FF;

    /// <summary>The alpha bits of a little-endian BGRA pixel.</summary>
    private const uint AlphaMask = 0xFF000000;

    /// <summary>The shift between red and blue in a packed pixel.</summary>
    private const int SwapShift = 16;

    /// <summary>The byte offset of blue in the source RGBA pixel.</summary>
    private const int BlueByte = 2;

    /// <summary>The byte offset of alpha in either pixel order.</summary>
    private const int AlphaByte = 3;

    /// <summary>Writes a 24-bit bitmap for opaque pixels or a V4 bitmap with alpha.</summary>
    /// <param name="pixels">The validated packed top-down RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer that receives the BMP file.</param>
    /// <param name="cancellationToken">Cancels scanning and output.</param>
    internal static void EncodeSmallest(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        if (IsOpaque(pixels, cancellationToken))
        {
            var header = new BmpHeader(size, BmpHeader.InformationLength, BmpHeader.BlueGreenRedDepth, BmpCompression.RedGreenBlue, TopDown: false);
            BmpOpaqueEncoder.Encode(pixels, header, PixelSizes.RgbaBytes, destination, cancellationToken);
            return;
        }

        Encode(pixels, size, destination, cancellationToken);
    }

    /// <summary>Appends a BMP file without changing the input pixels or premultiplying alpha.</summary>
    /// <param name="pixels">The packed top-down RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer that receives the BMP file.</param>
    /// <param name="cancellationToken">Cancels header and pixel output.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        var imageLength = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, imageLength);
        var header = new BmpHeader(size, BmpHeader.V4Length, BmpHeader.DoubleWordDepth, BmpCompression.BitFields, TopDown: true);
        BmpOutputHeader.Write(destination, header, (uint)imageLength, [], [RedMask, GreenMask, BlueMask, AlphaMask]);
        var rowBytes = size.Width * PixelSizes.RgbaBytes;
        for (var offset = 0; offset < imageLength; offset += rowBytes)
        {
            WriteRow(pixels.Slice(offset, rowBytes), destination, cancellationToken);
        }
    }

    /// <summary>Checks whether the fourth channel can be omitted without changing any pixels.</summary>
    /// <param name="pixels">The packed RGBA8 raster.</param>
    /// <param name="cancellationToken">Cancels the scan between blocks.</param>
    /// <returns>Whether every alpha byte is fully opaque.</returns>
    private static bool IsOpaque(ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, MaximumChunkBytes);
            if (!BlockIsOpaque(pixels[..length]))
            {
                return false;
            }

            pixels = pixels[length..];
        }

        return true;
    }

    /// <summary>Checks every alpha byte in a bounded block.</summary>
    /// <param name="pixels">A block of packed RGBA8 pixels.</param>
    /// <returns>Whether every alpha byte is fully opaque.</returns>
    private static bool BlockIsOpaque(ReadOnlySpan<byte> pixels)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            var mask = Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);
            while (pixels.Length >= Vector128<byte>.Count)
            {
                var pixel = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(pixels));
                if (!Vector128.EqualsAll(pixel & mask, mask))
                {
                    return false;
                }

                pixels = pixels[Vector128<byte>.Count..];
            }
        }

        for (var offset = AlphaByte; offset < pixels.Length; offset += PixelSizes.RgbaBytes)
        {
            if (pixels[offset] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes one scanline in bounded blocks without requesting a contiguous whole image.</summary>
    /// <param name="source">The packed source row, without padding.</param>
    /// <param name="destination">The file writer at the first pixel of the row.</param>
    /// <param name="cancellationToken">Cancels conversion and output between blocks.</param>
    private static void WriteRow(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, MaximumChunkBytes);
            ConvertPixels(source[..length], destination.GetSpan(length), Vector128.IsHardwareAccelerated);
            destination.Advance(length);
            source = source[length..];
        }
    }

    /// <summary>Swaps red and blue without modifying green or alpha.</summary>
    /// <param name="source">The packed RGBA source pixels.</param>
    /// <param name="destination">The storage for the same pixels in BGRA order.</param>
    /// <param name="vectorize">Whether hardware SIMD on little-endian packed pixels is enabled.</param>
    private static void ConvertPixels(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize)
        {
            var keep = Vector128.Create(GreenMask | AlphaMask);
            var red = Vector128.Create(RedMask);
            var blue = Vector128.Create(BlueMask);
            while (source.Length >= Vector128<byte>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source)).AsUInt32();
                var unchanged = pixels & keep;
                var swapped = ((pixels & blue) << SwapShift) | ((pixels & red) >>> SwapShift);
                (unchanged | swapped).AsByte().StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[Vector128<byte>.Count..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        for (var offset = 0; offset < source.Length; offset += PixelSizes.RgbaBytes)
        {
            destination[offset] = source[offset + BlueByte];
            destination[offset + 1] = source[offset + 1];
            destination[offset + BlueByte] = source[offset];
            destination[offset + AlphaByte] = source[offset + AlphaByte];
        }
    }
}
