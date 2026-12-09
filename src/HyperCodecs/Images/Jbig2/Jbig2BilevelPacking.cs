// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Converts straight RGBA8 to byte-aligned black-one scan lines on a white backdrop.</summary>
internal static class Jbig2BilevelPacking
{
    /// <summary>The red channel's integer luminance weight.</summary>
    private const uint RedWeight = 77;

    /// <summary>The green channel's integer luminance weight.</summary>
    private const uint GreenWeight = 150;

    /// <summary>The blue channel's integer luminance weight.</summary>
    private const uint BlueWeight = 29;

    /// <summary>The normalized luminance weights' sum.</summary>
    private const uint WeightScale = RedWeight + GreenWeight + BlueWeight;

    /// <summary>The weighted luminance of opaque white.</summary>
    private const uint WhiteLevel = byte.MaxValue * WeightScale;

    /// <summary>The first neutral shade that maps to white after composition.</summary>
    private const uint WhiteThreshold = 128;

    /// <summary>The maximum weighted darkness, multiplied by alpha, that maps to white.</summary>
    private const uint DarknessThreshold = (byte.MaxValue - WhiteThreshold) * WeightScale * byte.MaxValue;

    /// <summary>The number of pixels represented by one packed byte.</summary>
    private const int PixelsPerByte = 8;

    /// <summary>The number of red-green-blue-alpha pixels processed per vector.</summary>
    private const int PixelsPerVector = 4;

    /// <summary>The number of input bytes converted to one packed byte.</summary>
    private const int SourceBytesPerPackedByte = PixelsPerByte * ImageSize.PixelBytes;

    /// <summary>The shift from the least-significant byte to green on a little-endian lane.</summary>
    private const int GreenShift = 8;

    /// <summary>The shift from the least-significant byte to blue on a little-endian lane.</summary>
    private const int BlueShift = GreenShift * sizeof(ushort);

    /// <summary>The shift from the least-significant byte to alpha on a little-endian lane.</summary>
    private const int AlphaShift = BlueShift + GreenShift;

    /// <summary>The blue channel index in a straight RGBA8 pixel.</summary>
    private const int BlueIndex = sizeof(ushort);

    /// <summary>The alpha channel index in a straight RGBA8 pixel.</summary>
    private const int AlphaIndex = ImageSize.PixelBytes - 1;

    /// <summary>Checks cancellation at each row and every 512 packed bytes within a row.</summary>
    private const int CancellationMask = 0x1FF;

    /// <summary>Gets the nibble reversal table for the vector lane masks.</summary>
    private static ReadOnlySpan<byte> ReverseNibbles =>
        [0x0, 0x8, 0x4, 0xC, 0x2, 0xA, 0x6, 0xE, 0x1, 0x9, 0x5, 0xD, 0x3, 0xB, 0x7, 0xF];

    /// <summary>Packs red-green-blue pixels below mid-grey after alpha composition onto white as black bits.</summary>
    /// <param name="source">Exactly the image's top-down straight RGBA8 pixels.</param>
    /// <param name="size">The validated dimensions.</param>
    /// <param name="destination">One byte-aligned black-one row for each source row.</param>
    /// <param name="vectorize">Whether to use vector instructions when the host supports them.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    internal static void Pack(ReadOnlySpan<byte> source, ImageSize size, Span<byte> destination, bool vectorize, CancellationToken cancellationToken)
    {
        var redGreenBlueAlphaStride = size.Width * ImageSize.PixelBytes;
        var bilevelStride = BilevelBitmap.GetStride(size.Width);
        var useVectors = vectorize && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian;
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var redGreenBlueAlpha = source.Slice(row * redGreenBlueAlphaStride, redGreenBlueAlphaStride);
            var packed = destination.Slice(row * bilevelStride, bilevelStride);
            PackRow(redGreenBlueAlpha, packed, useVectors, cancellationToken);
        }
    }

    /// <summary>Packs one row, clearing any unused bits at the right edge.</summary>
    /// <param name="source">One complete RGBA8 row.</param>
    /// <param name="destination">The byte-aligned black-one output row.</param>
    /// <param name="vectorize">Whether to begin with vector groups.</param>
    /// <param name="cancellationToken">Cancels wide rows.</param>
    private static void PackRow(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize, CancellationToken cancellationToken)
    {
        var index = vectorize ? PackVectors(source, destination, cancellationToken) : 0;
        for (; index < destination.Length; index++)
        {
            if ((index & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var offset = index * SourceBytesPerPackedByte;
            var count = Math.Min(SourceBytesPerPackedByte, source.Length - offset);
            destination[index] = PackScalar(source.Slice(offset, count));
        }
    }

    /// <summary>Writes eight classifications per destination byte with the most significant pixel first.</summary>
    /// <param name="source">One complete little-endian RGBA8 row.</param>
    /// <param name="destination">The byte-aligned black-one output row.</param>
    /// <param name="cancellationToken">Cancels wide rows.</param>
    /// <returns>The number of complete bytes written.</returns>
    private static int PackVectors(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var groups = source.Length / SourceBytesPerPackedByte;
        ref var pixels = ref MemoryMarshal.GetReference(MemoryMarshal.Cast<byte, uint>(source));
        for (var index = 0; index < groups; index++)
        {
            if ((index & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var offset = (nuint)(index * PixelsPerByte);
            var first = Classify(Vector128.LoadUnsafe(ref pixels, offset));
            var second = Classify(Vector128.LoadUnsafe(ref pixels, offset + (nuint)PixelsPerVector));
            destination[index] = (byte)((ReverseNibbles[first] << PixelsPerVector) | ReverseNibbles[second]);
        }

        return groups;
    }

    /// <summary>Returns a lane mask for four pixels below the shared black-white threshold.</summary>
    /// <param name="pixels">Four little-endian straight RGBA8 pixels.</param>
    /// <returns>One low-order bit per black pixel in lane order.</returns>
    private static int Classify(Vector128<uint> pixels)
    {
        var channelMask = Vector128.Create((uint)byte.MaxValue);
        var red = pixels & channelMask;
        var green = Vector128.ShiftRightLogical(pixels, GreenShift) & channelMask;
        var blue = Vector128.ShiftRightLogical(pixels, BlueShift) & channelMask;
        var alpha = Vector128.ShiftRightLogical(pixels, AlphaShift);
        var light = (red * Vector128.Create(RedWeight)) + (green * Vector128.Create(GreenWeight)) + (blue * Vector128.Create(BlueWeight));
        var darkness = (Vector128.Create(WhiteLevel) - light) * alpha;
        return (int)Vector128.GreaterThan(darkness, Vector128.Create(DarknessThreshold)).ExtractMostSignificantBits();
    }

    /// <summary>Packs up to eight pixels without reading past the row's last column.</summary>
    /// <param name="pixels">One to eight straight RGBA8 pixels.</param>
    /// <returns>Black-one samples in the high bits, with any remaining bits zero.</returns>
    private static byte PackScalar(ReadOnlySpan<byte> pixels)
    {
        var packed = 0;
        var shift = PixelsPerByte - 1;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var light = (pixels[offset] * RedWeight) + (pixels[offset + 1] * GreenWeight) + (pixels[offset + BlueIndex] * BlueWeight);

            // Compare the composited shade without separately rounding its red-green-blue or dividing by alpha's scale.
            var darkness = (WhiteLevel - light) * pixels[offset + AlphaIndex];
            packed |= (darkness > DarknessThreshold ? 1 : 0) << shift;
            shift--;
        }

        return (byte)packed;
    }
}
