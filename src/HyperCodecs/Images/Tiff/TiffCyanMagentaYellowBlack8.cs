// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Approximates red-green-blue from the TIFF 6.0 section 16 cyan-magenta-yellow-black ink order, without colour management.</summary>
internal static class TiffCyanMagentaYellowBlack8
{
    /// <summary>The three colour channels and the black ink channel.</summary>
    private const int Channels = 4;

    /// <summary>The output blue byte and its corresponding yellow ink channel.</summary>
    private const int Blue = PackedRedGreenBlueSamples.PixelBytes - 1;

    /// <summary>The bytes in a packed output block of four pixels.</summary>
    private const int BlockBytes = Channels * PackedRedGreenBlueSamples.PixelBytes;

    /// <summary>Repeats each black-ink sample across the channels of its pixel.</summary>
    private static readonly Vector128<byte> BlackIndices =
        Vector128.Create((byte)0x03, 0x03, 0x03, 0x03, 0x07, 0x07, 0x07, 0x07, 0x0B, 0x0B, 0x0B, 0x0B, 0x0F, 0x0F, 0x0F, 0x0F);

    /// <summary>Checks whether a segment row has four adjacent ink bytes per pixel.</summary>
    /// <param name="samples">The validated TIFF sample layout.</param>
    /// <returns>Whether the row can use the packed byte kernel.</returns>
    internal static bool CanWrite(TiffSampleLayout samples) => samples is
    {
        Photo: TiffPhotometric.Separated,
        Bits: TiffSampleLayout.ByteBits,
        Format: TiffSampleLayout.UnsignedInteger,
        Samples: Channels,
        Planar: false,
    };

    /// <summary>Gets the established rounding bias for the multiplicative cyan-magenta-yellow-black approximation.</summary>
    /// <param name="conversion">The selected precision rule.</param>
    /// <returns>The numerator bias before division by 255.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Bias(TiffRasterConversion conversion)
    {
        const int HalfByteRange = (byte.MaxValue + 1) / 2;
        return conversion == TiffRasterConversion.Nearest ? HalfByteRange : 0;
    }

    /// <summary>Converts only the visible pixels of a row, excluding strip or tile padding.</summary>
    /// <param name="source">The first visible pixel followed by the remaining encoded ink bytes.</param>
    /// <param name="destination">The exact RGB24 output span.</param>
    /// <param name="conversion">The selected precision rule.</param>
    internal static void Write(ReadOnlySpan<byte> source, Span<byte> destination, TiffRasterConversion conversion)
    {
        var bias = Bias(conversion);
        if (Vector128.IsHardwareAccelerated)
        {
            var multiplierBias = Vector128.Create((ushort)(bias + 1));
            var invert = Vector128.Create(byte.MaxValue);
            while (destination.Length >= BlockBytes)
            {
                var light = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source)) ^ invert;
                var black = Vector128.Shuffle(light, BlackIndices);
                var low = Vector128.WidenLower(light) * Vector128.WidenLower(black);
                var high = Vector128.WidenUpper(light) * Vector128.WidenUpper(black);
                PackedRedGreenBlueSamples.WriteBlock(Vector128.Narrow(DivideBy255(low + multiplierBias), DivideBy255(high + multiplierBias)), destination);
                source = source[Vector128<byte>.Count..];
                destination = destination[BlockBytes..];
            }
        }

        while (!destination.IsEmpty)
        {
            var black = byte.MaxValue - source[PackedRedGreenBlueSamples.PixelBytes];
            destination[0] = Scale(source[0], black, bias);
            destination[1] = Scale(source[1], black, bias);
            destination[Blue] = Scale(source[Blue], black, bias);
            source = source[Channels..];
            destination = destination[PackedRedGreenBlueSamples.PixelBytes..];
        }
    }

    /// <summary>Applies one ink value to the complement of the black channel.</summary>
    /// <param name="ink">The stored cyan, magenta or yellow ink sample.</param>
    /// <param name="light">The complement of the black ink sample.</param>
    /// <param name="bias">The numerator bias for the selected rounding rule.</param>
    /// <returns>The resulting byte channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte Scale(byte ink, int light, int bias) => (byte)((((byte.MaxValue - ink) * light) + bias) / byte.MaxValue);

    /// <summary>Divides products biased by one by 255, with exact truncation and no lane overflow.</summary>
    /// <param name="biased">Ink complement products plus the rounding bias and one.</param>
    /// <returns>The quotient in each lane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> DivideBy255(Vector128<ushort> biased) =>
        (biased + (biased >> TiffSampleLayout.ByteBits)) >> TiffSampleLayout.ByteBits;
}
