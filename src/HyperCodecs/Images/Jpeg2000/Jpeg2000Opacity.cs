// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Applies image-wide straight or premultiplied opacity to a packed JP2 row (T.800 I.5.3.6).</summary>
internal static class Jpeg2000Opacity
{
    /// <summary>The bit offset of green in a little-endian packed pixel.</summary>
    private const int GreenShift = 8;

    /// <summary>The bit offset of blue in a little-endian packed pixel.</summary>
    private const int BlueShift = GreenShift + GreenShift;

    /// <summary>The bit offset of opacity in a little-endian packed pixel.</summary>
    private const int AlphaShift = BlueShift + GreenShift;

    /// <summary>Isolates the colour bytes of a little-endian packed pixel.</summary>
    private const uint Colors = 0x00FFFFFF;

    /// <summary>Attaches opacity to four pixels at a time, using scalar divisions only for nonopaque premultiplied colours.</summary>
    /// <typeparam name="T">The reconstructed integer or floating-point sample type.</typeparam>
    /// <param name="opacity">The reconstructed opacity plane samples for this row.</param>
    /// <param name="pixels">The colour pixels in native RGBA order.</param>
    /// <param name="premultiplied">Whether to recover straight colour from the stored samples.</param>
    internal static void MergeRow<T>(ReadOnlySpan<T> opacity, Span<uint> pixels, bool premultiplied)
        where T : unmanaged
    {
        var offset = 0;
        if (Jpeg2000ByteOrder.UsesVectors(BitConverter.IsLittleEndian, Vector128.IsHardwareAccelerated))
        {
            var fullOpacity = Vector128.Create((uint)byte.MaxValue);
            for (; offset <= opacity.Length - Vector128<uint>.Count; offset += Vector128<uint>.Count)
            {
                var alpha = ReadVector(opacity, offset);
                if (!premultiplied)
                {
                    var colour = Vector128.LoadUnsafe(in pixels[offset]) & Vector128.Create(Colors);
                    (colour | (alpha << AlphaShift)).StoreUnsafe(ref pixels[offset]);
                }
                else if (alpha != fullOpacity)
                {
                    ApplyBlock(pixels[offset..], alpha);
                }
            }
        }

        for (; offset < opacity.Length; offset++)
        {
            var alpha = typeof(T) == typeof(int)
                ? Jpeg2000Pixels.Unsigned(MemoryMarshal.Cast<T, int>(opacity)[offset])
                : Jpeg2000Pixels.Unsigned(MemoryMarshal.Cast<T, float>(opacity)[offset]);
            pixels[offset] = Apply(pixels[offset], alpha, premultiplied);
        }
    }

    /// <summary>Attaches one opacity sample and recovers straight colours when needed.</summary>
    /// <param name="pixel">The packed colour pixel in native order.</param>
    /// <param name="alpha">The unsigned eight-bit opacity.</param>
    /// <param name="premultiplied">Whether the colour bytes are premultiplied.</param>
    /// <returns>The straight-alpha pixel in native order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Apply(uint pixel, uint alpha, bool premultiplied)
    {
        var colour = Jpeg2000Pixels.Native(pixel) & Colors;
        if (premultiplied && alpha != byte.MaxValue)
        {
            colour = alpha == 0 ? 0 : Unpremultiply(colour, (int)alpha);
        }

        return Jpeg2000Pixels.Native(colour | (alpha << AlphaShift));
    }

    /// <summary>Normalizes four reconstructed opacity samples.</summary>
    /// <typeparam name="T">The reconstructed sample type.</typeparam>
    /// <param name="opacity">The samples for the row.</param>
    /// <param name="offset">The first sample of the vector.</param>
    /// <returns>The unsigned eight-bit opacities in four lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> ReadVector<T>(ReadOnlySpan<T> opacity, int offset)
        where T : unmanaged => typeof(T) == typeof(int)
            ? Jpeg2000Pixels.Unsigned(Vector128.LoadUnsafe(in MemoryMarshal.Cast<T, int>(opacity)[offset]))
            : Jpeg2000Pixels.Unsigned(Vector128.LoadUnsafe(in MemoryMarshal.Cast<T, float>(opacity)[offset]));

    /// <summary>Applies a mixed block of opacity to premultiplied pixels.</summary>
    /// <param name="pixels">The writable pixels starting at this block.</param>
    /// <param name="alpha">The normalized opacity values.</param>
    private static void ApplyBlock(Span<uint> pixels, Vector128<uint> alpha)
    {
        for (var lane = 0; lane < Vector128<uint>.Count; lane++)
        {
            pixels[lane] = Apply(pixels[lane], alpha.GetElement(lane), true);
        }
    }

    /// <summary>Recovers each colour from the packed premultiplied value (T.800 equation I-3).</summary>
    /// <param name="pixel">The little-endian colour bytes.</param>
    /// <param name="alpha">The nonzero opacity.</param>
    /// <returns>The three straight colour bytes.</returns>
    private static uint Unpremultiply(uint pixel, int alpha)
    {
        var red = (uint)PackedRedGreenBlueAlphaSamples.Unpremultiply((byte)pixel, alpha);
        var green = (uint)PackedRedGreenBlueAlphaSamples.Unpremultiply((byte)(pixel >> GreenShift), alpha);
        var blue = (uint)PackedRedGreenBlueAlphaSamples.Unpremultiply((byte)(pixel >> BlueShift), alpha);
        return red | (green << GreenShift) | (blue << BlueShift);
    }
}
