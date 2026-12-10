// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Scales premultiplied rows by a per-pixel amount, or makes a tinted copy of their alpha, four pixels at a time.</summary>
internal static class MaskRows
{
    /// <summary>The pixels handled together.</summary>
    private const int Pixels = 4;

    /// <summary>The bits in a channel.</summary>
    private const int ChannelBits = 8;

    /// <summary>Four amounts that are all full.</summary>
    private const uint AllFull = uint.MaxValue;

    /// <summary>Gets the shuffle that copies each of four amount bytes to its pixel's four channels.</summary>
    private static ReadOnlySpan<byte> SpreadAmount => [0x00, 0x00, 0x00, 0x00, 0x01, 0x01, 0x01, 0x01, 0x02, 0x02, 0x02, 0x02, 0x03, 0x03, 0x03, 0x03];

    /// <summary>Gets the shuffle that copies each pixel's alpha to its four channels.</summary>
    private static ReadOnlySpan<byte> SpreadAlpha => [0x03, 0x03, 0x03, 0x03, 0x07, 0x07, 0x07, 0x07, 0x0B, 0x0B, 0x0B, 0x0B, 0x0F, 0x0F, 0x0F, 0x0F];

    /// <summary>
    /// Multiplies each pixel's colour by its amount and leaves alpha alone, which darkens toward black and keeps premultiplied pixels
    /// valid. Full amounts leave pixels as they are.
    /// </summary>
    /// <param name="target">The pixels, one for each amount.</param>
    /// <param name="amounts">Each pixel's amount, 255 for all of it.</param>
    internal static void Darken(Span<byte> target, ReadOnlySpan<byte> amounts)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        ref var from = ref MemoryMarshal.GetReference(amounts);
        var spread = Vector128.Create(SpreadAmount);
        var alphaLanes = FramePixel.AlphaLanes;
        var pixel = 0;
        for (; pixel <= amounts.Length - Pixels; pixel += Pixels)
        {
            var word = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref from, pixel));
            if (word == AllFull)
            {
                continue;
            }

            ref var at = ref Unsafe.Add(ref to, pixel * FramePixel.Bytes);
            var factors = Vector128.Shuffle(Vector128.CreateScalarUnsafe(word).AsByte(), spread) | alphaLanes;
            ByteScale.Multiply(Vector128.LoadUnsafe(ref at), factors).StoreUnsafe(ref at);
        }

        for (; pixel < amounts.Length; pixel++)
        {
            var amount = Unsafe.Add(ref from, pixel);
            for (var channel = 0; channel < FramePixel.AlphaIndex; channel++)
            {
                ref var value = ref Unsafe.Add(ref to, (pixel * FramePixel.Bytes) + channel);
                value = (byte)ByteScale.DivideBy255(value * amount);
            }
        }
    }

    /// <summary>Multiplies each pixel by the alpha of the matching mask pixel; runs of opaque mask pixels leave pixels as they are.</summary>
    /// <param name="target">The premultiplied pixels.</param>
    /// <param name="mask">The mask pixels, as long as the target.</param>
    internal static void ScaleByAlpha(Span<byte> target, ReadOnlySpan<byte> mask)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        ref var from = ref MemoryMarshal.GetReference(mask);
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            for (; index <= target.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                var factors = Vector256.Shuffle(Vector256.LoadUnsafe(ref from, (nuint)index), FramePixel.AlphaBroadcast256);
                if (factors != Vector256<byte>.AllBitsSet)
                {
                    ByteScale.Multiply(Vector256.LoadUnsafe(ref to, (nuint)index), factors).StoreUnsafe(ref to, (nuint)index);
                }
            }
        }

        for (; index <= target.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var factors = Vector128.Shuffle(Vector128.LoadUnsafe(ref from, (nuint)index), FramePixel.AlphaBroadcast);
            ByteScale.Multiply(Vector128.LoadUnsafe(ref to, (nuint)index), factors).StoreUnsafe(ref to, (nuint)index);
        }

        for (; index < target.Length; index += FramePixel.Bytes)
        {
            var amount = Unsafe.Add(ref from, index + FramePixel.AlphaIndex);
            for (var channel = 0; channel < FramePixel.Bytes; channel++)
            {
                ref var value = ref Unsafe.Add(ref to, index + channel);
                value = (byte)ByteScale.DivideBy255(value * amount);
            }
        }
    }

    /// <summary>Writes one colour scaled by each source pixel's alpha, which keeps a shape's outline and drops its colours.</summary>
    /// <param name="target">The tinted pixels written, as long as the source.</param>
    /// <param name="source">The premultiplied pixels whose alpha is used.</param>
    /// <param name="color">The premultiplied colour word.</param>
    internal static void Tint(Span<byte> target, ReadOnlySpan<byte> source, uint color)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        ref var from = ref MemoryMarshal.GetReference(source);
        var colors = Vector128.Create(color).AsByte();
        var alphas = Vector128.Create(SpreadAlpha);
        var index = 0;
        for (; index <= source.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var spread = Vector128.Shuffle(Vector128.LoadUnsafe(ref from, (nuint)index), alphas);
            ByteScale.Multiply(colors, spread).StoreUnsafe(ref to, (nuint)index);
        }

        for (; index < source.Length; index += FramePixel.Bytes)
        {
            var alpha = Unsafe.Add(ref from, index + FramePixel.AlphaIndex);
            for (var channel = 0; channel < FramePixel.Bytes; channel++)
            {
                Unsafe.Add(ref to, index + channel) = (byte)ByteScale.DivideBy255((int)((color >> (channel * ChannelBits)) & byte.MaxValue) * alpha);
            }
        }
    }
}
