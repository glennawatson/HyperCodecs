// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Combines rows of premultiplied four-byte pixels, with alpha in the last byte.</summary>
internal static class PremultipliedBlend
{
    /// <summary>The largest channel value.</summary>
    private const int ChannelMax = byte.MaxValue;

    /// <summary>The bits in a byte.</summary>
    private const int ByteShift = 8;

    /// <summary>The shift of the alpha byte in a pixel read as a little-endian integer.</summary>
    private const int AlphaShift = 24;

    /// <summary>The shift that copies the lower two bytes of a pixel into its upper two.</summary>
    private const int HalfShift = 16;

    /// <summary>The alpha bits of a pixel read as a little-endian integer.</summary>
    private const uint AlphaMask = 0xFF000000;

    /// <summary>Combines a source row with a destination row of the same length.</summary>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="source">The drawn pixels.</param>
    /// <param name="mode">How the pixels combine.</param>
    internal static void Compose(Span<uint> destination, ReadOnlySpan<uint> source, ImageBlendMode mode)
    {
        switch (mode)
        {
            case ImageBlendMode.Source:
            {
                source.CopyTo(destination);
                break;
            }

            case ImageBlendMode.SourceOver:
            {
                Over(destination, source);
                break;
            }

            default:
            {
                Add(destination, source);
                break;
            }
        }
    }

    /// <summary>Draws premultiplied pixels over a destination row.</summary>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="source">The drawn pixels.</param>
    internal static void Over(Span<uint> destination, ReadOnlySpan<uint> source)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var from = ref MemoryMarshal.GetReference(source);
            ref var to = ref MemoryMarshal.GetReference(destination);
            var alphaMask = Vector128.Create(AlphaMask);
            for (; index <= source.Length - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref from, (nuint)index);
                if ((pixels & alphaMask) == alphaMask)
                {
                    // Opaque pixels cover what is under them.
                    pixels.StoreUnsafe(ref to, (nuint)index);
                    continue;
                }

                if (pixels == Vector128<uint>.Zero)
                {
                    // Clear pixels leave what is under them.
                    continue;
                }

                var alpha = pixels >>> AlphaShift;
                alpha |= alpha << ByteShift;
                alpha |= alpha << HalfShift;
                var under = Vector128.LoadUnsafe(ref to, (nuint)index).AsByte();
                Vector128.AddSaturate(pixels.AsByte(), ByteScale.Multiply(under, ~alpha.AsByte())).AsUInt32().StoreUnsafe(ref to, (nuint)index);
            }
        }

        for (; index < source.Length; index++)
        {
            destination[index] = OverPixel(source[index], destination[index]);
        }
    }

    /// <summary>Adds premultiplied pixels to a destination row, stopping each channel at 255.</summary>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="source">The drawn pixels.</param>
    internal static void Add(Span<uint> destination, ReadOnlySpan<uint> source)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var from = ref MemoryMarshal.GetReference(source);
            ref var to = ref MemoryMarshal.GetReference(destination);
            for (; index <= source.Length - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                var sum = Vector128.AddSaturate(Vector128.LoadUnsafe(ref from, (nuint)index).AsByte(), Vector128.LoadUnsafe(ref to, (nuint)index).AsByte());
                sum.AsUInt32().StoreUnsafe(ref to, (nuint)index);
            }
        }

        for (; index < source.Length; index++)
        {
            destination[index] = AddPixel(source[index], destination[index]);
        }
    }

    /// <summary>Scales every channel of a row by an opacity.</summary>
    /// <param name="pixels">The premultiplied pixels.</param>
    /// <param name="opacity">The opacity, out of 255.</param>
    internal static void Scale(Span<uint> pixels, byte opacity)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var first = ref MemoryMarshal.GetReference(pixels);
            var factor = Vector128.Create(opacity);
            for (; index <= pixels.Length - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                ByteScale.Multiply(Vector128.LoadUnsafe(ref first, (nuint)index).AsByte(), factor).AsUInt32().StoreUnsafe(ref first, (nuint)index);
            }
        }

        for (; index < pixels.Length; index++)
        {
            pixels[index] = ScalePixel(pixels[index], opacity);
        }
    }

    /// <summary>Draws one premultiplied pixel over another.</summary>
    /// <param name="source">The drawn pixel.</param>
    /// <param name="destination">The pixel under it.</param>
    /// <returns>The combined pixel.</returns>
    internal static uint OverPixel(uint source, uint destination)
    {
        var inverse = ChannelMax - (int)(source >> AlphaShift);
        var result = 0U;
        for (var shift = 0; shift <= AlphaShift; shift += ByteShift)
        {
            var channel = (int)((source >> shift) & ChannelMax) + ByteScale.DivideBy255((int)((destination >> shift) & ChannelMax) * inverse);
            result |= (uint)Math.Min(ChannelMax, channel) << shift;
        }

        return result;
    }

    /// <summary>Adds one premultiplied pixel to another, stopping each channel at 255.</summary>
    /// <param name="source">The drawn pixel.</param>
    /// <param name="destination">The pixel under it.</param>
    /// <returns>The combined pixel.</returns>
    internal static uint AddPixel(uint source, uint destination)
    {
        var result = 0U;
        for (var shift = 0; shift <= AlphaShift; shift += ByteShift)
        {
            var channel = (int)((source >> shift) & ChannelMax) + (int)((destination >> shift) & ChannelMax);
            result |= (uint)Math.Min(ChannelMax, channel) << shift;
        }

        return result;
    }

    /// <summary>Scales every channel of a pixel by an opacity.</summary>
    /// <param name="pixel">The premultiplied pixel.</param>
    /// <param name="opacity">The opacity, out of 255.</param>
    /// <returns>The scaled pixel.</returns>
    internal static uint ScalePixel(uint pixel, byte opacity)
    {
        var result = 0U;
        for (var shift = 0; shift <= AlphaShift; shift += ByteShift)
        {
            result |= (uint)ByteScale.DivideBy255((int)((pixel >> shift) & ChannelMax) * opacity) << shift;
        }

        return result;
    }
}
