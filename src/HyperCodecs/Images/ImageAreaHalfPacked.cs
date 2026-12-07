// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images;

/// <summary>Averages complete pairs of channels stored independently in four-byte pixels.</summary>
internal static class ImageAreaHalfPacked
{
    /// <summary>The two source columns contributing to each output pixel.</summary>
    private const int Columns = ImageAreaHalfReduction.Step;

    /// <summary>The number of contributing samples for each channel.</summary>
    private const int Samples = Columns * Columns;

    /// <summary>Reduces complete pairs with vectors and a scalar tail.</summary>
    /// <param name="top">The packed pixels in the first row.</param>
    /// <param name="bottom">The packed pixels in the second row.</param>
    /// <param name="output">Receives one pixel for each pair of columns.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void ReducePairs(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, Span<byte> output)
    {
        var index = Vector128.IsHardwareAccelerated ? ReduceVectors(top, bottom, output) : 0;
        for (; index < output.Length; index += ImageSize.PixelBytes)
        {
            var left = index * Columns;
            var right = left + ImageSize.PixelBytes;
            for (var channel = 0; channel < ImageSize.PixelBytes; channel++)
            {
                output[index + channel] = (byte)((top[left + channel] + top[right + channel] + bottom[left + channel] + bottom[right + channel] + Columns) / Samples);
            }
        }
    }

    /// <summary>Processes four output pixels at a time by separating the two contributors on each row.</summary>
    /// <param name="top">The packed pixels in the first row.</param>
    /// <param name="bottom">The packed pixels in the second row.</param>
    /// <param name="output">Receives the reduced pixels.</param>
    /// <returns>The number of output bytes written.</returns>
    private static int ReduceVectors(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, Span<byte> output)
    {
        var first = MemoryMarshal.Cast<byte, Vector128<byte>>(top);
        var second = MemoryMarshal.Cast<byte, Vector128<byte>>(bottom);
        var result = MemoryMarshal.Cast<byte, Vector128<byte>>(output);
        for (var index = 0; index < result.Length; index++)
        {
            var start = index * Columns;
            VectorUnzip.SeparateDoubleWords(first[start], first[start + 1], out var topEven, out var topOdd);
            VectorUnzip.SeparateDoubleWords(second[start], second[start + 1], out var bottomEven, out var bottomOdd);
            var low = Average(Vector128.WidenLower(topEven), Vector128.WidenLower(topOdd), Vector128.WidenLower(bottomEven), Vector128.WidenLower(bottomOdd));
            var high = Average(Vector128.WidenUpper(topEven), Vector128.WidenUpper(topOdd), Vector128.WidenUpper(bottomEven), Vector128.WidenUpper(bottomOdd));
            result[index] = Vector128.Narrow(low, high);
        }

        return result.Length * Vector128<byte>.Count;
    }

    /// <summary>Averages the four contributor channels, rounding ties up.</summary>
    /// <param name="topEven">The first pixel from the first row.</param>
    /// <param name="topOdd">The second pixel from the first row.</param>
    /// <param name="bottomEven">The first pixel from the second row.</param>
    /// <param name="bottomOdd">The second pixel from the second row.</param>
    /// <returns>The rounded channel means.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Average(Vector128<ushort> topEven, Vector128<ushort> topOdd, Vector128<ushort> bottomEven, Vector128<ushort> bottomOdd) =>
        (topEven + topOdd + bottomEven + bottomOdd + Vector128.Create((ushort)Columns)) >> Columns;
}
