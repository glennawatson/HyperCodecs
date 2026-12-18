// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Reads the brightness of pixels: each BGRA pixel becomes one byte, the weighted sum of its colours, which a reader of scans, forms
/// or page pictures wants before it looks for dark marks, lines or letters. The alpha channel is not used.
/// </summary>
public static class ImageLuma
{
    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>The weight of red out of 256, close to the 0.299 of Rec. 601.</summary>
    private const int RedWeight = 77;

    /// <summary>The weight of green out of 256, close to the 0.587 of Rec. 601.</summary>
    private const int GreenWeight = 150;

    /// <summary>The weight of blue out of 256, close to the 0.114 of Rec. 601.</summary>
    private const int BlueWeight = 29;

    /// <summary>The shift that divides a weighted sum by 256.</summary>
    private const int WeightShift = 8;

    /// <summary>The place of green in a pixel's bytes.</summary>
    private const int GreenOffset = 1;

    /// <summary>The place of red in a pixel's bytes.</summary>
    private const int RedOffset = 2;

    /// <summary>The pixels a 256 bit vector of 32 bit values holds.</summary>
    private const int LanePixels = 8;

    /// <summary>The pixels a 128 bit vector of 32 bit values holds.</summary>
    private const int HalfLanePixels = 4;

    /// <summary>The pixels one step of the 128 bit path converts.</summary>
    private const int HalfBlockPixels = HalfLanePixels * 4;

    /// <summary>The start of the third vector of a 128 bit step.</summary>
    private const int HalfThirdLane = HalfLanePixels * 2;

    /// <summary>The start of the fourth vector of a 128 bit step.</summary>
    private const int HalfFourthLane = HalfLanePixels * 3;

    /// <summary>The start of the third vector of a 256 bit step.</summary>
    private const int ThirdLane = LanePixels * 2;

    /// <summary>The start of the fourth vector of a 256 bit step.</summary>
    private const int FourthLane = LanePixels * 3;

    /// <summary>The pixels one step of the 256 bit path converts.</summary>
    private const int BlockPixels = LanePixels * 4;

    /// <summary>The shift that brings green to the low byte of a pixel.</summary>
    private const int GreenShift = 8;

    /// <summary>The shift that brings red to the low byte of a pixel.</summary>
    private const int RedShift = 16;

    /// <summary>The mask of one colour in a 256 bit vector of pixels.</summary>
    private static readonly Vector256<uint> ChannelLanes = Vector256.Create(0xFFU);

    /// <summary>The mask of one colour in a 128 bit vector of pixels.</summary>
    private static readonly Vector128<uint> ChannelLanes128 = Vector128.Create(0xFFU);

    /// <summary>Converts BGRA pixels to one byte of brightness each, 32 pixels at a time where 256 bit vectors are accelerated.</summary>
    /// <param name="bgra">The pixels, four bytes each, in blue, green, red, alpha order.</param>
    /// <param name="luma">The destination, one byte per pixel; only as many pixels as fit in both spans are converted.</param>
    public static void FromBgra(ReadOnlySpan<byte> bgra, Span<byte> luma)
    {
        var count = Math.Min(bgra.Length / BytesPerPixel, luma.Length);
        var i = 0;
        if (Vector256.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            var pixels = MemoryMarshal.Cast<byte, uint>(bgra);
            for (; i <= count - BlockPixels; i += BlockPixels)
            {
                var low = Vector256.Narrow(Luma(Vector256.Create(pixels.Slice(i, LanePixels))), Luma(Vector256.Create(pixels.Slice(i + LanePixels, LanePixels))));
                var high = Vector256.Narrow(Luma(Vector256.Create(pixels.Slice(i + ThirdLane, LanePixels))), Luma(Vector256.Create(pixels.Slice(i + FourthLane, LanePixels))));
                Vector256.Narrow(low, high).CopyTo(luma.Slice(i, BlockPixels));
            }
        }

        if (i == 0 && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            // Processors with 128 bit vectors only (such as ARM) take 16 pixels a step.
            var pixels = MemoryMarshal.Cast<byte, uint>(bgra);
            for (; i <= count - HalfBlockPixels; i += HalfBlockPixels)
            {
                var low = Vector128.Narrow(Luma(Vector128.Create(pixels.Slice(i, HalfLanePixels))), Luma(Vector128.Create(pixels.Slice(i + HalfLanePixels, HalfLanePixels))));
                var high = Vector128.Narrow(
                    Luma(Vector128.Create(pixels.Slice(i + HalfThirdLane, HalfLanePixels))),
                    Luma(Vector128.Create(pixels.Slice(i + HalfFourthLane, HalfLanePixels))));
                Vector128.Narrow(low, high).CopyTo(luma.Slice(i, HalfBlockPixels));
            }
        }

        for (; i < count; i++)
        {
            var pixel = bgra.Slice(i * BytesPerPixel, BytesPerPixel);
            luma[i] = (byte)(((pixel[0] * BlueWeight) + (pixel[GreenOffset] * GreenWeight) + (pixel[RedOffset] * RedWeight)) >> WeightShift);
        }
    }

    /// <summary>Computes the brightness of four little endian BGRA pixels.</summary>
    /// <param name="pixels">The pixels as 0xAARRGGBB.</param>
    /// <returns>The brightness of each, from 0 to 255.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Luma(Vector128<uint> pixels) =>
        (((pixels & ChannelLanes128) * BlueWeight)
            + (((pixels >> GreenShift) & ChannelLanes128) * GreenWeight)
            + (((pixels >> RedShift) & ChannelLanes128) * RedWeight)) >> WeightShift;

    /// <summary>Computes the brightness of eight little endian BGRA pixels.</summary>
    /// <param name="pixels">The pixels as 0xAARRGGBB.</param>
    /// <returns>The brightness of each, from 0 to 255.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<uint> Luma(Vector256<uint> pixels) =>
        (((pixels & ChannelLanes) * BlueWeight)
            + (((pixels >> GreenShift) & ChannelLanes) * GreenWeight)
            + (((pixels >> RedShift) & ChannelLanes) * RedWeight)) >> WeightShift;
}
