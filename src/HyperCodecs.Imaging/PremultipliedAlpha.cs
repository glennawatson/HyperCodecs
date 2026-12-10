// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Converts rows of four-byte pixels, alpha last, between straight and premultiplied alpha.</summary>
internal static class PremultipliedAlpha
{
    /// <summary>The largest channel value.</summary>
    private const int ChannelMax = byte.MaxValue;

    /// <summary>Half of 256, added before the divide by 255 so it rounds to nearest.</summary>
    private const int RoundingBias = 128;

    /// <summary>The bits in a byte.</summary>
    private const int ByteShift = 8;

    /// <summary>The index of the alpha byte in a pixel.</summary>
    private const int AlphaIndex = FramePixel.AlphaIndex;

    /// <summary>Multiplies each colour channel by its pixel's alpha, rounding to nearest. Alpha is unchanged.</summary>
    /// <param name="source">The straight pixels.</param>
    /// <param name="destination">The premultiplied pixels, the same length as the source. It may be the source itself.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Premultiply(ReadOnlySpan<byte> source, Span<byte> destination) =>
        Premultiply(source, destination, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);

    /// <summary>Multiplies each colour channel by its pixel's alpha with the chosen vector widths, so tests can reach each path.</summary>
    /// <param name="source">The straight pixels.</param>
    /// <param name="destination">The premultiplied pixels, the same length as the source. It may be the source itself.</param>
    /// <param name="wide">Whether to use 256-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    /// <param name="narrow">Whether to use 128-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Premultiply(ReadOnlySpan<byte> source, Span<byte> destination, bool wide, bool narrow) =>
        Premultiply<SamePixelOrder>(source, destination, wide, narrow);

    /// <summary>Multiplies each colour channel by its pixel's alpha and writes the colour bytes in an order, with the chosen vector widths.</summary>
    /// <typeparam name="TOrder">How the colour bytes are ordered in the destination.</typeparam>
    /// <param name="source">The straight pixels.</param>
    /// <param name="destination">The premultiplied pixels, the same length as the source. It may be the source itself.</param>
    /// <param name="wide">Whether to use 256-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    /// <param name="narrow">Whether to use 128-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    internal static void Premultiply<TOrder>(ReadOnlySpan<byte> source, Span<byte> destination, bool wide, bool narrow)
        where TOrder : struct, IPixelOrder
    {
        var index = 0;
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        if (wide)
        {
            var colourLanes = ~FramePixel.AlphaLanes256;
            for (; index <= source.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                var pixels = TOrder.Arrange(Vector256.LoadUnsafe(ref from, (nuint)index));

                // Each alpha byte multiplies its own pixel; the alpha lane multiplies by 255, which leaves it unchanged.
                // Opaque pixels are unchanged by the multiply, so a run of them skips it.
                var factors = Vector256.Shuffle(pixels, FramePixel.AlphaBroadcast256) | FramePixel.AlphaLanes256;
                var premultiplied = (pixels | colourLanes) == Vector256<byte>.AllBitsSet ? pixels : ByteScale.Multiply(pixels, factors);
                premultiplied.StoreUnsafe(ref to, (nuint)index);
            }
        }

        if (narrow)
        {
            var colourLanes = ~FramePixel.AlphaLanes;
            for (; index <= source.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var pixels = TOrder.Arrange(Vector128.LoadUnsafe(ref from, (nuint)index));
                var factors = Vector128.Shuffle(pixels, FramePixel.AlphaBroadcast) | FramePixel.AlphaLanes;
                var premultiplied = (pixels | colourLanes) == Vector128<byte>.AllBitsSet ? pixels : ByteScale.Multiply(pixels, factors);
                premultiplied.StoreUnsafe(ref to, (nuint)index);
            }
        }

        PremultiplyScalars<TOrder>(source[index..], destination[index..]);
    }

    /// <summary>Divides each colour channel by its pixel's alpha, rounding to nearest. A clear pixel becomes all zeros.</summary>
    /// <param name="source">The premultiplied pixels.</param>
    /// <param name="destination">The straight pixels, the same length as the source. It may be the source itself.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Unpremultiply(ReadOnlySpan<byte> source, Span<byte> destination) =>
        Unpremultiply(source, destination, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);

    /// <summary>Divides each colour channel by its pixel's alpha with the chosen vector widths, so tests can reach each path.</summary>
    /// <param name="source">The premultiplied pixels.</param>
    /// <param name="destination">The straight pixels, the same length as the source. It may be the source itself.</param>
    /// <param name="wide">Whether to use 256-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    /// <param name="narrow">Whether to use 128-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    internal static void Unpremultiply(ReadOnlySpan<byte> source, Span<byte> destination, bool wide, bool narrow)
    {
        var index = 0;
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        if (wide)
        {
            var colourLanes = ~FramePixel.AlphaLanes256;
            for (; index <= source.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                var pixels = Vector256.LoadUnsafe(ref from, (nuint)index);

                // Opaque pixels are already straight, so a run of them skips the divide.
                var straight = (pixels | colourLanes) == Vector256<byte>.AllBitsSet ? pixels : DivideWide(pixels);
                straight.StoreUnsafe(ref to, (nuint)index);
            }
        }

        if (narrow)
        {
            var colourLanes = ~FramePixel.AlphaLanes;
            for (; index <= source.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref from, (nuint)index);
                var straight = (pixels | colourLanes) == Vector128<byte>.AllBitsSet ? pixels : Divide(pixels);
                straight.StoreUnsafe(ref to, (nuint)index);
            }
        }

        for (; index < source.Length; index += FramePixel.Bytes)
        {
            UnpremultiplyPixel(source.Slice(index, FramePixel.Bytes), destination.Slice(index, FramePixel.Bytes));
        }
    }

    /// <summary>Divides one premultiplied pixel's colour channels by its alpha.</summary>
    /// <param name="source">The premultiplied pixel.</param>
    /// <param name="destination">The straight pixel.</param>
    private static void UnpremultiplyPixel(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        int alpha = source[AlphaIndex];
        if (alpha == 0)
        {
            destination[..FramePixel.Bytes].Clear();
            return;
        }

        var half = alpha >> 1;
        for (var channel = 0; channel < AlphaIndex; channel++)
        {
            destination[channel] = (byte)Math.Min(ChannelMax, ((source[channel] * ChannelMax) + half) / alpha);
        }

        destination[AlphaIndex] = (byte)alpha;
    }

    /// <summary>Unpremultiplies four pixels, computing each channel as the floor of (c × 255 + ⌊a / 2⌋) / a in single precision.</summary>
    /// <param name="pixels">The premultiplied pixels.</param>
    /// <returns>The straight pixels.</returns>
    /// <remarks>
    /// The numerator stays below 2^24 and the true quotient is at least 1/255 from the next integer unless it is one, so the
    /// correctly rounded float division never crosses an integer and truncation gives the exact integer quotient.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Divide(Vector128<byte> pixels)
    {
        var alphas = Vector128.Shuffle(pixels, FramePixel.AlphaBroadcast);
        var valueLow = Vector128.WidenLower(pixels);
        var valueHigh = Vector128.WidenUpper(pixels);
        var alphaLow = Vector128.WidenLower(alphas);
        var alphaHigh = Vector128.WidenUpper(alphas);
        var low = Vector128.Narrow(DivideLanes(Vector128.WidenLower(valueLow), Vector128.WidenLower(alphaLow)), DivideLanes(Vector128.WidenUpper(valueLow), Vector128.WidenUpper(alphaLow)));
        var high = Vector128.Narrow(DivideLanes(Vector128.WidenLower(valueHigh), Vector128.WidenLower(alphaHigh)), DivideLanes(Vector128.WidenUpper(valueHigh), Vector128.WidenUpper(alphaHigh)));
        var straight = Vector128.Narrow(low, high);

        // The alpha lanes keep their stored value; a clear pixel's colour lanes come out as zero from DivideLanes.
        return Vector128.ConditionalSelect(FramePixel.AlphaLanes, pixels, straight);
    }

    /// <summary>Divides four channel values by their pixel's alpha, rounding to nearest and stopping at 255.</summary>
    /// <param name="values">The premultiplied channel values.</param>
    /// <param name="alphas">The alpha of each value's pixel.</param>
    /// <returns>The straight values, or zero where the alpha is zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> DivideLanes(Vector128<uint> values, Vector128<uint> alphas)
    {
        // Signed lanes convert with one instruction on every vector set; every value here is far below int.MaxValue.
        var signedAlphas = alphas.AsInt32();
        var numerator = Vector128.ConvertToSingle((values.AsInt32() * ChannelMax) + (signedAlphas >> 1));

        // A zero alpha gives NaN or infinity here, which converts to an undefined value, but those lanes are cleared below.
        var quotient = Vector128.ConvertToInt32Native(numerator / Vector128.ConvertToSingle(signedAlphas));
        var straight = Vector128.Min(quotient, Vector128.Create(ChannelMax));
        return Vector128.AndNot(straight, Vector128.Equals(signedAlphas, Vector128<int>.Zero)).AsUInt32();
    }

    /// <summary>Unpremultiplies eight pixels the same way as the 128-bit overload.</summary>
    /// <param name="pixels">The premultiplied pixels.</param>
    /// <returns>The straight pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<byte> DivideWide(Vector256<byte> pixels)
    {
        var alphas = Vector256.Shuffle(pixels, FramePixel.AlphaBroadcast256);
        var valueLow = Vector256.WidenLower(pixels);
        var valueHigh = Vector256.WidenUpper(pixels);
        var alphaLow = Vector256.WidenLower(alphas);
        var alphaHigh = Vector256.WidenUpper(alphas);
        var low = Vector256.Narrow(
            DivideWideLanes(Vector256.WidenLower(valueLow), Vector256.WidenLower(alphaLow)),
            DivideWideLanes(Vector256.WidenUpper(valueLow), Vector256.WidenUpper(alphaLow)));
        var high = Vector256.Narrow(
            DivideWideLanes(Vector256.WidenLower(valueHigh), Vector256.WidenLower(alphaHigh)),
            DivideWideLanes(Vector256.WidenUpper(valueHigh), Vector256.WidenUpper(alphaHigh)));
        return Vector256.ConditionalSelect(FramePixel.AlphaLanes256, pixels, Vector256.Narrow(low, high));
    }

    /// <summary>Divides eight channel values by their pixel's alpha the same way as the 128-bit overload.</summary>
    /// <param name="values">The premultiplied channel values.</param>
    /// <param name="alphas">The alpha of each value's pixel.</param>
    /// <returns>The straight values, or zero where the alpha is zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<uint> DivideWideLanes(Vector256<uint> values, Vector256<uint> alphas)
    {
        var signedAlphas = alphas.AsInt32();
        var numerator = Vector256.ConvertToSingle((values.AsInt32() * ChannelMax) + (signedAlphas >> 1));
        var quotient = Vector256.ConvertToInt32Native(numerator / Vector256.ConvertToSingle(signedAlphas));
        var straight = Vector256.Min(quotient, Vector256.Create(ChannelMax));
        return Vector256.AndNot(straight, Vector256.Equals(signedAlphas, Vector256<int>.Zero)).AsUInt32();
    }

    /// <summary>Premultiplies the pixels the vectors left, one at a time.</summary>
    /// <typeparam name="TOrder">How the colour bytes are ordered in the destination.</typeparam>
    /// <param name="source">The straight pixels.</param>
    /// <param name="destination">The premultiplied pixels. It may be the source itself.</param>
    private static void PremultiplyScalars<TOrder>(ReadOnlySpan<byte> source, Span<byte> destination)
        where TOrder : struct, IPixelOrder
    {
        Span<byte> colours = stackalloc byte[AlphaIndex];
        for (var index = 0; index < source.Length; index += FramePixel.Bytes)
        {
            // All three are read before any is written, because a reordered write may land on a byte not yet read.
            var alpha = source[index + AlphaIndex];
            for (var channel = 0; channel < AlphaIndex; channel++)
            {
                colours[TOrder.Place(channel)] = (byte)ByteScale.DivideBy255(source[index + channel] * alpha);
            }

            colours.CopyTo(destination[index..]);
            destination[index + AlphaIndex] = alpha;
        }
    }
}
