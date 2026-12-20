// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Writes grayscale samples or thresholded bitmap bits from packed RGBA pixels.</summary>
internal static class NetpbmGrayRaster
{
    /// <summary>The number of PBM pixels stored in one output byte.</summary>
    internal const int BitsPerByte = 8;

    /// <summary>The first grayscale sample that produces a white PBM pixel.</summary>
    internal const byte WhiteThreshold = 128;

    /// <summary>The number of fractional bits in the BT.709 luma weights.</summary>
    private const int WeightBits = 16;

    /// <summary>The red weight, rounded to 16 fractional bits.</summary>
    private const int RedWeight = 13_933;

    /// <summary>The green weight, rounded to 16 fractional bits.</summary>
    private const int GreenWeight = 46_871;

    /// <summary>The blue weight, rounded to 16 fractional bits.</summary>
    private const int BlueWeight = 4732;

    /// <summary>The bias that rounds luma to the nearest byte.</summary>
    private const int Rounding = 1 << (WeightBits - 1);

    /// <summary>The offset of blue within a packed RGBA pixel.</summary>
    private const int Blue = 2;

    /// <summary>The bit offset of green in a little-endian RGBA lane.</summary>
    private const int GreenShift = BitsPerByte;

    /// <summary>The bit offset of blue in a little-endian RGBA lane.</summary>
    private const int BlueShift = Blue * BitsPerByte;

    /// <summary>The number of source bytes in a block that produces sixteen grayscale samples.</summary>
    private const int RedGreenBlueAlphaBlockBytes = 16 * PixelSizes.RgbaBytes;

    /// <summary>The number of source bytes in a block that produces four grayscale samples.</summary>
    private const int RedGreenBlueAlphaQuadBytes = RedGreenBlueAlphaBlockBytes / PixelSizes.RgbaBytes;

    /// <summary>The offset of the third quad in a sixteen-pixel block.</summary>
    private const int ThirdQuadOffset = 2 * RedGreenBlueAlphaQuadBytes;

    /// <summary>The offset of the fourth quad in a sixteen-pixel block.</summary>
    private const int FourthQuadOffset = 3 * RedGreenBlueAlphaQuadBytes;

    /// <summary>Reverses lane order within each byte so PBM puts the first pixel in its most significant bit.</summary>
    private static readonly Vector128<byte> BitmapOrder =
        Vector128.Create((byte)0x07, 0x06, 0x05, 0x04, 0x03, 0x02, 0x01, 0x00, 0x0F, 0x0E, 0x0D, 0x0C, 0x0B, 0x0A, 0x09, 0x08);

    /// <summary>Writes luma values directly from encoded RGB channels, ignoring alpha.</summary>
    /// <param name="source">A whole number of packed RGBA pixels.</param>
    /// <param name="destination">Exactly one grayscale byte per input pixel.</param>
    /// <param name="vectorize">Whether to use SIMD when supported.</param>
    internal static void WriteGray(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            while (source.Length >= RedGreenBlueAlphaBlockBytes)
            {
                GrayBlock(source).StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[RedGreenBlueAlphaBlockBytes..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = GrayPixel(source);
            source = source[PixelSizes.RgbaBytes..];
        }
    }

    /// <summary>Writes black pixels as set bits and zeroes any unused low bits at the end of the row.</summary>
    /// <param name="source">A row of packed RGBA pixels, or a chunk ending at a byte boundary.</param>
    /// <param name="destination">Space for the packed bitmap bytes.</param>
    /// <param name="vectorize">Whether to use SIMD when supported.</param>
    internal static void WriteBitmap(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            while (source.Length >= RedGreenBlueAlphaBlockBytes)
            {
                var ordered = Vector128.Shuffle(GrayBlock(source), BitmapOrder);
                var black = Vector128.LessThan(ordered, Vector128.Create(WhiteThreshold));
                BinaryPrimitives.WriteUInt16LittleEndian(destination, (ushort)black.ExtractMostSignificantBits());
                source = source[RedGreenBlueAlphaBlockBytes..];
                destination = destination[sizeof(ushort)..];
            }
        }

        PackBitmapTail(source, destination);
    }

    /// <summary>Computes the rounded BT.709 luma of one encoded RGB pixel.</summary>
    /// <param name="pixel">The span beginning with the pixel.</param>
    /// <returns>The grayscale sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte GrayPixel(ReadOnlySpan<byte> pixel) =>
        (byte)(((pixel[0] * RedWeight) + (pixel[1] * GreenWeight) + (pixel[Blue] * BlueWeight) + Rounding) >> WeightBits);

    /// <summary>Packs remaining bitmap pixels one output byte at a time.</summary>
    /// <param name="source">The remaining RGBA pixels.</param>
    /// <param name="destination">The remaining bitmap bytes.</param>
    private static void PackBitmapTail(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        for (var index = 0; index < destination.Length; index++)
        {
            var count = Math.Min(source.Length / PixelSizes.RgbaBytes, BitsPerByte);
            var bits = 0;
            for (var pixel = 0; pixel < count; pixel++)
            {
                var black = GrayPixel(source) < WhiteThreshold ? 1 : 0;
                bits |= black << (BitsPerByte - 1 - pixel);
                source = source[PixelSizes.RgbaBytes..];
            }

            destination[index] = (byte)bits;
        }
    }

    /// <summary>Computes sixteen grayscale bytes in raster order.</summary>
    /// <param name="source">The packed RGBA pixels.</param>
    /// <returns>The grayscale samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> GrayBlock(ReadOnlySpan<byte> source)
    {
        var low = Vector128.Narrow(GrayQuad(source), GrayQuad(source[RedGreenBlueAlphaQuadBytes..]));
        var high = Vector128.Narrow(GrayQuad(source[ThirdQuadOffset..]), GrayQuad(source[FourthQuadOffset..]));
        return Vector128.Narrow(low, high);
    }

    /// <summary>Computes four grayscale samples with the same integer rounding as the scalar path.</summary>
    /// <param name="source">The packed RGBA pixels.</param>
    /// <returns>The grayscale samples, one per lane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> GrayQuad(ReadOnlySpan<byte> source)
    {
        var redGreenBlueAlpha = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source)).AsUInt32();
        var mask = Vector128.Create((uint)byte.MaxValue);
        var red = (redGreenBlueAlpha & mask) * Vector128.Create((uint)RedWeight);
        var green = (Vector128.ShiftRightLogical(redGreenBlueAlpha, GreenShift) & mask) * Vector128.Create((uint)GreenWeight);
        var blue = (Vector128.ShiftRightLogical(redGreenBlueAlpha, BlueShift) & mask) * Vector128.Create((uint)BlueWeight);
        return Vector128.ShiftRightLogical(red + green + blue + Vector128.Create((uint)Rounding), WeightBits);
    }
}
