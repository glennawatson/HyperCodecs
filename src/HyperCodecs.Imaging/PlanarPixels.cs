// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Splits interleaved RGBA bytes into four float planes and merges them back, four pixels per 16-byte vector. A 4×4 byte transpose turns
/// four pixels into four channels, so no channel is read one byte at a time.
/// </summary>
internal static class PlanarPixels
{
    /// <summary>The largest channel value.</summary>
    private const float ChannelMax = byte.MaxValue;

    /// <summary>Added before truncating so values round to nearest.</summary>
    private const float Half = 0.5F;

    /// <summary>The index of the blue plane.</summary>
    private const int BluePlane = 2;

    /// <summary>The index of the alpha plane.</summary>
    private const int AlphaPlane = 3;

    /// <summary>Gets the shuffle that turns four RGBA pixels into four runs of one channel, and back, since the transpose is its own inverse.</summary>
    private static Vector128<byte> Transpose => Vector128.Create((byte)0x0, 0x4, 0x8, 0xC, 0x1, 0x5, 0x9, 0xD, 0x2, 0x6, 0xA, 0xE, 0x3, 0x7, 0xB, 0xF);

    /// <summary>Splits pixels into four planes of channel values from 0 to 255.</summary>
    /// <param name="pixels">The interleaved pixels.</param>
    /// <param name="planes">The four planes, each <paramref name="stride"/> floats apart.</param>
    /// <param name="stride">The floats between planes.</param>
    internal static void Split(ReadOnlySpan<byte> pixels, Span<float> planes, int stride)
    {
        ref var from = ref MemoryMarshal.GetReference(pixels);
        ref var red = ref MemoryMarshal.GetReference(planes);
        ref var green = ref Unsafe.Add(ref red, stride);
        ref var blue = ref Unsafe.Add(ref red, stride * BluePlane);
        ref var alpha = ref Unsafe.Add(ref red, stride * AlphaPlane);
        var count = pixels.Length / FramePixel.Bytes;
        var pixel = 0;
        for (; pixel <= count - Vector128<float>.Count; pixel += Vector128<float>.Count)
        {
            var runs = Vector128.Shuffle(Vector128.LoadUnsafe(ref from, (nuint)(pixel * FramePixel.Bytes)), Transpose);
            var low = Vector128.WidenLower(runs);
            var high = Vector128.WidenUpper(runs);
            Vector128.ConvertToSingle(Vector128.WidenLower(low).AsInt32()).StoreUnsafe(ref red, (nuint)pixel);
            Vector128.ConvertToSingle(Vector128.WidenUpper(low).AsInt32()).StoreUnsafe(ref green, (nuint)pixel);
            Vector128.ConvertToSingle(Vector128.WidenLower(high).AsInt32()).StoreUnsafe(ref blue, (nuint)pixel);
            Vector128.ConvertToSingle(Vector128.WidenUpper(high).AsInt32()).StoreUnsafe(ref alpha, (nuint)pixel);
        }

        for (; pixel < count; pixel++)
        {
            var at = pixel * FramePixel.Bytes;
            Unsafe.Add(ref red, pixel) = pixels[at];
            Unsafe.Add(ref green, pixel) = pixels[at + 1];
            Unsafe.Add(ref blue, pixel) = pixels[at + BluePlane];
            Unsafe.Add(ref alpha, pixel) = pixels[at + AlphaPlane];
        }
    }

    /// <summary>
    /// Merges four planes back into pixels, clamping each channel to 0 to 255 and each colour to its alpha, then rounding to nearest,
    /// so the result stays premultiplied.
    /// </summary>
    /// <param name="planes">The four planes, each <paramref name="stride"/> floats apart.</param>
    /// <param name="stride">The floats between planes.</param>
    /// <param name="pixels">The interleaved pixels written.</param>
    internal static void Merge(ReadOnlySpan<float> planes, int stride, Span<byte> pixels)
    {
        ref var red = ref MemoryMarshal.GetReference(planes);
        ref var green = ref Unsafe.Add(ref red, stride);
        ref var blue = ref Unsafe.Add(ref red, stride * BluePlane);
        ref var alpha = ref Unsafe.Add(ref red, stride * AlphaPlane);
        ref var to = ref MemoryMarshal.GetReference(pixels);
        var count = pixels.Length / FramePixel.Bytes;
        var pixel = 0;
        for (; pixel <= count - Vector128<float>.Count; pixel += Vector128<float>.Count)
        {
            var opacity = Vector128.Min(Vector128.Max(Vector128.LoadUnsafe(ref alpha, (nuint)pixel), Vector128<float>.Zero), Vector128.Create(ChannelMax));
            var r = Rounded(Vector128.LoadUnsafe(ref red, (nuint)pixel), opacity);
            var g = Rounded(Vector128.LoadUnsafe(ref green, (nuint)pixel), opacity);
            var b = Rounded(Vector128.LoadUnsafe(ref blue, (nuint)pixel), opacity);
            var a = Vector128.ConvertToInt32Native(opacity + Vector128.Create(Half)).AsUInt32();
            var runs = Vector128.Narrow(Vector128.Narrow(r, g), Vector128.Narrow(b, a));
            Vector128.Shuffle(runs, Transpose).StoreUnsafe(ref to, (nuint)(pixel * FramePixel.Bytes));
        }

        for (; pixel < count; pixel++)
        {
            var at = pixel * FramePixel.Bytes;
            var opacity = Math.Clamp(Unsafe.Add(ref alpha, pixel), 0, ChannelMax);
            pixels[at] = Round(Unsafe.Add(ref red, pixel), opacity);
            pixels[at + 1] = Round(Unsafe.Add(ref green, pixel), opacity);
            pixels[at + BluePlane] = Round(Unsafe.Add(ref blue, pixel), opacity);
            pixels[at + AlphaPlane] = (byte)(opacity + Half);
        }
    }

    /// <summary>Clamps four colour values to 0 and their alpha, then rounds them.</summary>
    /// <param name="values">The colour values.</param>
    /// <param name="opacity">The clamped alpha values.</param>
    /// <returns>The rounded values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Rounded(Vector128<float> values, Vector128<float> opacity)
    {
        // The value is already within 0 to 255.5, so the platform's own conversion needs none of the saturating fix-ups.
        return Vector128.ConvertToInt32Native(Vector128.Min(Vector128.Max(values, Vector128<float>.Zero), opacity) + Vector128.Create(Half)).AsUInt32();
    }

    /// <summary>Clamps one colour value to 0 and its alpha, then rounds it.</summary>
    /// <param name="value">The colour value.</param>
    /// <param name="opacity">The clamped alpha.</param>
    /// <returns>The rounded value.</returns>
    private static byte Round(float value, float opacity) => (byte)(Math.Clamp(value, 0, opacity) + Half);
}
