// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Flattens straight BGRA over white before the JFIF colour conversion.</summary>
internal static class JpegBlueGreenRedAlphaMatte
{
    /// <summary>The position of the alpha byte in a packed pixel.</summary>
    internal const int AlphaIndex = ImageSize.PixelBytes - 1;

    /// <summary>The half-byte-range adjustment used for rounded division.</summary>
    private const int Rounding = byte.MaxValue / 2;

    /// <summary>The number of value bits in each sample byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The multiplier for dividing a biased word by 255 using its high product.</summary>
    private const ushort ByteReciprocal = 257;

    /// <summary>Swaps red and blue in every pixel.</summary>
    private static readonly Vector128<byte> RedGreenBlueOrder = Vector128.Create((byte)0x02, 0x01, 0x00, 0x03, 0x06, 0x05, 0x04, 0x07, 0x0A, 0x09, 0x08, 0x0B, 0x0E, 0x0D, 0x0C, 0x0F);

    /// <summary>Marks only the alpha bytes of a four-pixel vector.</summary>
    private static readonly Vector128<byte> AlphaMask = Vector128.Create((byte)0x00, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF);

    /// <summary>Broadcasts each alpha byte across its own pixel.</summary>
    private static readonly Vector128<byte> AlphaOrder = Vector128.Create((byte)0x03, 0x03, 0x03, 0x03, 0x07, 0x07, 0x07, 0x07, 0x0B, 0x0B, 0x0B, 0x0B, 0x0F, 0x0F, 0x0F, 0x0F);

    /// <summary>Composites one straight eight-bit channel over white.</summary>
    /// <param name="channel">The unassociated colour sample.</param>
    /// <param name="alpha">The opacity.</param>
    /// <returns>The composited sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Composite(int channel, int alpha) => byte.MaxValue - ((((byte.MaxValue - channel) * alpha) + Rounding) / byte.MaxValue);

    /// <summary>Composites four straight BGRA pixels over white and returns them in RGB order.</summary>
    /// <param name="pixels">Four packed pixels with alpha in every fourth byte.</param>
    /// <returns>Four packed RGB pixels whose fourth bytes are unused.</returns>
    internal static Vector128<byte> Composite(Vector128<byte> pixels)
    {
        var redGreenBlue = Vector128.Shuffle(pixels, RedGreenBlueOrder);
        if ((pixels & AlphaMask) == AlphaMask)
        {
            return redGreenBlue;
        }

        var alpha = Vector128.Shuffle(pixels, AlphaOrder);
        var lower = CompositeChannels(Vector128.WidenLower(redGreenBlue), Vector128.WidenLower(alpha));
        var upper = CompositeChannels(Vector128.WidenUpper(redGreenBlue), Vector128.WidenUpper(alpha));
        return Vector128.Narrow(lower, upper);
    }

    /// <summary>Composites eight straight BGRA pixels in parallel on AVX2.</summary>
    /// <param name="pixels">Eight packed pixels with alpha in each fourth byte.</param>
    /// <returns>Eight packed RGB pixels whose fourth bytes are unused.</returns>
    internal static Vector256<byte> CompositeWide(Vector256<byte> pixels)
    {
        var redGreenBlue = Avx2.Shuffle(pixels, Vector256.Create(RedGreenBlueOrder, RedGreenBlueOrder));
        var mask = Vector256.Create(AlphaMask, AlphaMask);
        if ((pixels & mask) == mask)
        {
            return redGreenBlue;
        }

        var alpha = Avx2.Shuffle(pixels, Vector256.Create(AlphaOrder, AlphaOrder));
        var lower = CompositeWideChannels(Vector256.WidenLower(redGreenBlue), Vector256.WidenLower(alpha));
        var upper = CompositeWideChannels(Vector256.WidenUpper(redGreenBlue), Vector256.WidenUpper(alpha));
        return Vector256.Narrow(lower, upper);
    }

    /// <summary>Composites eight channels using exact rounded division by 255 in word lanes.</summary>
    /// <param name="channels">The unassociated channel samples.</param>
    /// <param name="alpha">The corresponding opacity samples.</param>
    /// <returns>The composited channel samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> CompositeChannels(Vector128<ushort> channels, Vector128<ushort> alpha)
    {
        var white = Vector128.Create((ushort)byte.MaxValue);
        var biased = ((white - channels) * alpha) + Vector128.Create((ushort)(Rounding + 1));
        return white - ((biased + (biased >> ByteBits)) >> ByteBits);
    }

    /// <summary>Composites sixteen straight channels using the high word of the reciprocal product.</summary>
    /// <param name="channels">The unassociated channel samples.</param>
    /// <param name="alpha">The corresponding opacity samples.</param>
    /// <returns>The composited channel samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ushort> CompositeWideChannels(Vector256<ushort> channels, Vector256<ushort> alpha)
    {
        var white = Vector256.Create((ushort)byte.MaxValue);
        var biased = ((white - channels) * alpha) + Vector256.Create((ushort)(Rounding + 1));
        return white - Avx2.MultiplyHigh(biased, Vector256.Create(ByteReciprocal));
    }
}
