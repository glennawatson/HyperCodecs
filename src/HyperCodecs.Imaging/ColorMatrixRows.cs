// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Applies colour matrix columns to rows of premultiplied pixels. Every path adds the same products in the same order in single
/// precision, then keeps each colour between zero and the new alpha and rounds to nearest, so all paths give identical bytes.
/// </summary>
internal static class ColorMatrixRows
{
    /// <summary>Half a step, added before truncating so the conversion rounds to nearest.</summary>
    private const float Half = 0.5F;

    /// <summary>The index of the blue channel in a pixel.</summary>
    private const int BlueIndex = 2;

    /// <summary>Applies the columns to one row in place.</summary>
    /// <param name="row">The row's premultiplied pixels.</param>
    /// <param name="columns">The rearranged matrix.</param>
    /// <param name="wide">Whether to use 256-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    /// <param name="narrow">Whether to use 128-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    internal static void Apply(Span<byte> row, in ColorMatrixColumns columns, bool wide, bool narrow)
    {
        var index = 0;
        ref var start = ref MemoryMarshal.GetReference(row);
        if (wide || narrow)
        {
            var weights = ColorMatrixWeights.From(columns);
            if (wide)
            {
                for (; index <= row.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
                {
                    ColorMatrixPlanes.Apply(Vector256.LoadUnsafe(ref start, (nuint)index), weights).StoreUnsafe(ref start, (nuint)index);
                }
            }

            if (narrow)
            {
                for (; index <= row.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
                {
                    ColorMatrixPlanes.Apply(Vector128.LoadUnsafe(ref start, (nuint)index), weights).StoreUnsafe(ref start, (nuint)index);
                }
            }
        }

        for (; index < row.Length; index += FramePixel.Bytes)
        {
            ApplyScalar(row.Slice(index, FramePixel.Bytes), columns);
        }
    }

    /// <summary>Applies the columns to one pixel with scalar arithmetic in the vector paths' order.</summary>
    /// <param name="pixel">The pixel, changed in place.</param>
    /// <param name="columns">The columns.</param>
    private static void ApplyScalar(Span<byte> pixel, in ColorMatrixColumns columns)
    {
        float red = pixel[0];
        float green = pixel[1];
        float blue = pixel[BlueIndex];
        float alpha = pixel[FramePixel.AlphaIndex];
        var newAlpha = Channel(columns, FramePixel.AlphaIndex, red, green, blue, alpha);
        for (var channel = 0; channel < FramePixel.AlphaIndex; channel++)
        {
            pixel[channel] = (byte)(int)(Math.Min(Math.Max(Channel(columns, channel, red, green, blue, alpha), 0), newAlpha) + Half);
        }

        pixel[FramePixel.AlphaIndex] = (byte)(int)(Math.Max(newAlpha, 0) + Half);
    }

    /// <summary>Computes one output channel before limiting and rounding.</summary>
    /// <param name="columns">The columns.</param>
    /// <param name="channel">The output channel index.</param>
    /// <param name="red">The input red.</param>
    /// <param name="green">The input green.</param>
    /// <param name="blue">The input blue.</param>
    /// <param name="alpha">The input alpha.</param>
    /// <returns>The unrounded output.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Channel(in ColorMatrixColumns columns, int channel, float red, float green, float blue, float alpha) =>
        MathF.FusedMultiplyAdd(
            columns.FromAlpha.GetElement(channel),
            alpha,
            MathF.FusedMultiplyAdd(columns.FromBlue.GetElement(channel), blue, MathF.FusedMultiplyAdd(columns.FromGreen.GetElement(channel), green, columns.FromRed.GetElement(channel) * red)));
}
