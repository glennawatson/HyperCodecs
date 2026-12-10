// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Lays premultiplied colour over a row, scaled by per-pixel coverage: <c>result = colour × coverage + beneath × (1 − alpha × coverage)</c>.
/// Four pixels go at a time; runs of full coverage in an opaque colour are stored directly, and runs of no coverage are skipped.
/// </summary>
internal static class CoverageRows
{
    /// <summary>Four coverage bytes that are all full.</summary>
    private const uint AllCovered = uint.MaxValue;

    /// <summary>The pixels handled together.</summary>
    private const int Pixels = 4;

    /// <summary>The bits in a channel.</summary>
    private const int ChannelBits = 8;

    /// <summary>The shift that brings a colour word's alpha to its low byte.</summary>
    private const int AlphaShift = FramePixel.AlphaIndex * ChannelBits;

    /// <summary>Gets the shuffle that copies each of four coverage bytes to its pixel's four channels.</summary>
    private static ReadOnlySpan<byte> SpreadCoverage => [0x00, 0x00, 0x00, 0x00, 0x01, 0x01, 0x01, 0x01, 0x02, 0x02, 0x02, 0x02, 0x03, 0x03, 0x03, 0x03];

    /// <summary>Gets the shuffle that copies each pixel's alpha to its four channels.</summary>
    private static ReadOnlySpan<byte> SpreadAlpha => [0x03, 0x03, 0x03, 0x03, 0x07, 0x07, 0x07, 0x07, 0x0B, 0x0B, 0x0B, 0x0B, 0x0F, 0x0F, 0x0F, 0x0F];

    /// <summary>Lays one colour over a row.</summary>
    /// <param name="target">The row's pixels, one for each coverage byte.</param>
    /// <param name="coverage">The coverage of each pixel.</param>
    /// <param name="color">The premultiplied colour word.</param>
    internal static void Over(Span<byte> target, ReadOnlySpan<byte> coverage, uint color)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        ref var amounts = ref MemoryMarshal.GetReference(coverage);
        var colors = Vector128.Create(color).AsByte();
        var opaque = (color >> AlphaShift) == byte.MaxValue;
        var spread = Vector128.Create(SpreadCoverage);
        var alphas = Vector128.Create(SpreadAlpha);
        var pixel = 0;
        for (; pixel <= coverage.Length - Pixels; pixel += Pixels)
        {
            var word = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref amounts, pixel));
            if (word == 0)
            {
                continue;
            }

            ref var at = ref Unsafe.Add(ref to, pixel * FramePixel.Bytes);
            if (word == AllCovered && opaque)
            {
                colors.StoreUnsafe(ref at);
                continue;
            }

            Blend(ref at, colors, Vector128.Shuffle(Vector128.CreateScalarUnsafe(word).AsByte(), spread), alphas);
        }

        for (; pixel < coverage.Length; pixel++)
        {
            BlendOne(ref Unsafe.Add(ref to, pixel * FramePixel.Bytes), color, Unsafe.Add(ref amounts, pixel));
        }
    }

    /// <summary>Lays a row of colours over a row.</summary>
    /// <param name="target">The row's pixels, one for each coverage byte.</param>
    /// <param name="coverage">The coverage of each pixel.</param>
    /// <param name="colors">The premultiplied colour of each pixel.</param>
    internal static void Over(Span<byte> target, ReadOnlySpan<byte> coverage, ReadOnlySpan<byte> colors)
    {
        ref var to = ref MemoryMarshal.GetReference(target);
        ref var amounts = ref MemoryMarshal.GetReference(coverage);
        ref var from = ref MemoryMarshal.GetReference(colors);
        var spread = Vector128.Create(SpreadCoverage);
        var alphas = Vector128.Create(SpreadAlpha);
        var pixel = 0;
        for (; pixel <= coverage.Length - Pixels; pixel += Pixels)
        {
            var word = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref amounts, pixel));
            if (word == 0)
            {
                continue;
            }

            var source = Vector128.LoadUnsafe(ref from, (nuint)(pixel * FramePixel.Bytes));
            Blend(ref Unsafe.Add(ref to, pixel * FramePixel.Bytes), source, Vector128.Shuffle(Vector128.CreateScalarUnsafe(word).AsByte(), spread), alphas);
        }

        for (; pixel < coverage.Length; pixel++)
        {
            var color = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref from, pixel * FramePixel.Bytes));
            BlendOne(ref Unsafe.Add(ref to, pixel * FramePixel.Bytes), color, Unsafe.Add(ref amounts, pixel));
        }
    }

    /// <summary>Blends four pixels.</summary>
    /// <param name="at">The first pixel.</param>
    /// <param name="colors">The four premultiplied colours.</param>
    /// <param name="coverage">Each pixel's coverage, spread over its channels.</param>
    /// <param name="alphas">The shuffle that spreads alpha.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Blend(ref byte at, Vector128<byte> colors, Vector128<byte> coverage, Vector128<byte> alphas)
    {
        var source = ByteScale.Multiply(colors, coverage);
        var keep = ~Vector128.Shuffle(source, alphas);
        (source + ByteScale.Multiply(Vector128.LoadUnsafe(ref at), keep)).StoreUnsafe(ref at);
    }

    /// <summary>Blends one pixel.</summary>
    /// <param name="at">The pixel.</param>
    /// <param name="color">The premultiplied colour word.</param>
    /// <param name="coverage">The coverage.</param>
    private static void BlendOne(ref byte at, uint color, byte coverage)
    {
        if (coverage == 0)
        {
            return;
        }

        var alpha = ByteScale.DivideBy255((int)(color >> AlphaShift) * coverage);
        var keep = byte.MaxValue - alpha;
        for (var channel = 0; channel < FramePixel.Bytes; channel++)
        {
            ref var value = ref Unsafe.Add(ref at, channel);
            var source = ByteScale.DivideBy255((int)((color >> (channel * ChannelBits)) & byte.MaxValue) * coverage);
            value = (byte)(source + ByteScale.DivideBy255(value * keep));
        }
    }
}
