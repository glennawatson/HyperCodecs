// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video;

/// <summary>Converts 8 pixels at a time from Y, Cb and Cr to blue, green, red and alpha with 128 bit vectors; it gives the same pixels as <see cref="LumaChromaConverter.Pixel"/>.</summary>
internal static class LumaChromaKernel128
{
    /// <summary>The pixels converted in each step.</summary>
    private const int Step = 8;

    /// <summary>The pixels in one vector of 32 bit values.</summary>
    private const int HalfStep = Step >> 1;

    /// <summary>Gets the lanes that repeat each of the first two colour samples twice.</summary>
    private static Vector128<int> LowerDuplicate => Vector128.Create(0x0, 0x0, 0x1, 0x1);

    /// <summary>Gets the lanes that repeat each of the last two colour samples twice.</summary>
    private static Vector128<int> UpperDuplicate => Vector128.Create(0x2, 0x2, 0x3, 0x3);

    /// <summary>Converts as many whole steps of a row as fit.</summary>
    /// <param name="y">The luma samples.</param>
    /// <param name="u">The Cb samples.</param>
    /// <param name="v">The Cr samples.</param>
    /// <param name="matrix">The weights.</param>
    /// <param name="pixels">Receives the pixels.</param>
    /// <returns>The number of pixels converted, a multiple of 8.</returns>
    internal static int Convert(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels)
    {
        var weights = LumaChromaWeights128.From(matrix);
        ref readonly var lumaPlane = ref MemoryMarshal.GetReference(y);
        ref readonly var blueSamples = ref MemoryMarshal.GetReference(u);
        ref readonly var redSamples = ref MemoryMarshal.GetReference(v);
        ref var output = ref MemoryMarshal.GetReference(pixels);
        var x = 0;
        for (; x + Step <= y.Length; x += Step)
        {
            var luma = Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(in Unsafe.Add(ref Unsafe.AsRef(in lumaPlane), x))).AsByte());
            var chromaBlue = Colour(in blueSamples, x >> 1);
            var chromaRed = Colour(in redSamples, x >> 1);
            weights.Pixels(Vector128.WidenLower(luma).AsInt32(), Vector128.Shuffle(chromaBlue, LowerDuplicate), Vector128.Shuffle(chromaRed, LowerDuplicate)).StoreUnsafe(ref output, (nuint)x);
            weights.Pixels(
                Vector128.WidenUpper(luma).AsInt32(),
                Vector128.Shuffle(chromaBlue, UpperDuplicate),
                Vector128.Shuffle(chromaRed, UpperDuplicate)).StoreUnsafe(ref output, (nuint)(x + HalfStep));
        }

        return x;
    }

    /// <summary>Converts groups of pixels without duplicating chroma samples.</summary>
    /// <param name="y">The luma samples.</param>
    /// <param name="u">The Cb samples.</param>
    /// <param name="v">The Cr samples.</param>
    /// <param name="matrix">The conversion coefficients.</param>
    /// <param name="pixels">The converted pixels.</param>
    /// <returns>The number of pixels converted.</returns>
    internal static int ConvertFullChroma(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels)
    {
        var weights = LumaChromaWeights128.From(matrix);
        ref readonly var luma = ref MemoryMarshal.GetReference(y);
        ref readonly var blue = ref MemoryMarshal.GetReference(u);
        ref readonly var red = ref MemoryMarshal.GetReference(v);
        ref var output = ref MemoryMarshal.GetReference(pixels);
        var x = 0;
        for (; x <= y.Length - HalfStep; x += HalfStep)
        {
            weights.Pixels(Colour(in luma, x), Colour(in blue, x), Colour(in red, x)).StoreUnsafe(ref output, (nuint)x);
        }

        return x;
    }

    /// <summary>Reads four colour samples as 32 bit numbers.</summary>
    /// <param name="plane">The first sample of the colour plane.</param>
    /// <param name="firstSampleIndex">The index of the first sample to read.</param>
    /// <returns>The samples, one in each lane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Colour(ref readonly byte plane, int firstSampleIndex) =>
        Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<uint>(in Unsafe.Add(ref Unsafe.AsRef(in plane), firstSampleIndex))).AsByte())).AsInt32();
}
