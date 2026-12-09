// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decorrelates three centered planes before wavelet analysis (T.800 Annex G).</summary>
internal static class Jpeg2000ForwardComponents
{
    /// <summary>The maximum number of samples between cancellation checks.</summary>
    private const int ChunkSamples = 4096;

    /// <summary>The shift for the floor division in equation G-3.</summary>
    private const int AverageShift = 2;

    /// <summary>Applies the reversible component transform (T.800 G-3 through G-5).</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">Three adjacent, centered integer planes.</param>
    /// <param name="area">The sample count of each plane.</param>
    /// <param name="token">Cancels between sample chunks.</param>
    internal static void Reversible<T>(Span<T> source, int area, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        for (var start = 0; start < area; start += ChunkSamples)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(ChunkSamples, area - start);
            ReversibleChunk(source.Slice(start, length), source.Slice(area + start, length), source.Slice(area + area + start, length));
        }
    }

    /// <summary>Applies ICT to high-precision samples without rounding them to single precision.</summary>
    /// <param name="source">Three adjacent integer planes overwritten with normalized floating-point samples.</param>
    /// <param name="area">The sample count of each plane.</param>
    /// <param name="scale">The multiplier from native to eight-bit units.</param>
    /// <param name="token">Cancels between sample chunks.</param>
    internal static void Irreversible(Span<long> source, int area, double scale, CancellationToken token)
    {
        for (var start = 0; start < area; start += ChunkSamples)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(ChunkSamples, area - start);
            IrreversibleChunk(source.Slice(start, length), source.Slice(area + start, length), source.Slice(area + area + start, length), scale);
        }
    }

    /// <summary>Applies ICT and normalizes the results to eight-bit units without a second tile buffer (T.800 G-9 through G-11).</summary>
    /// <param name="source">Three adjacent integer planes overwritten with normalized floating-point samples.</param>
    /// <param name="area">The sample count of each plane.</param>
    /// <param name="scale">The common conversion from source to eight-bit units.</param>
    /// <param name="token">Cancels between sample chunks.</param>
    internal static void Irreversible(Span<int> source, int area, float scale, CancellationToken token)
    {
        for (var start = 0; start < area; start += ChunkSamples)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(ChunkSamples, area - start);
            IrreversibleChunk(source.Slice(start, length), source.Slice(area + start, length), source.Slice(area + area + start, length), scale);
        }
    }

    /// <summary>Replaces each sample triple with a luma estimate and two exact signed differences.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="first">The first component, overwritten with luma.</param>
    /// <param name="second">The second component, overwritten with the third-minus-second difference.</param>
    /// <param name="third">The third component, overwritten with the first-minus-second difference.</param>
    private static void ReversibleChunk<T>(Span<T> first, Span<T> second, Span<T> third)
        where T : unmanaged, IBinaryInteger<T>
    {
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; index <= first.Length - Vector<T>.Count; index += Vector<T>.Count)
            {
                var red = new Vector<T>(first[index..]);
                var green = new Vector<T>(second[index..]);
                var blue = new Vector<T>(third[index..]);
                var blueDifference = blue - green;
                var redDifference = red - green;
                (green + ((blueDifference + redDifference) >> AverageShift)).CopyTo(first[index..]);
                blueDifference.CopyTo(second[index..]);
                redDifference.CopyTo(third[index..]);
            }
        }

        for (; index < first.Length; index++)
        {
            var red = first[index];
            var green = second[index];
            var blue = third[index];
            var blueDifference = blue - green;
            var redDifference = red - green;
            first[index] = green + ((blueDifference + redDifference) >> AverageShift);
            second[index] = blueDifference;
            third[index] = redDifference;
        }
    }

    /// <summary>Replaces each centered integer sample triple with normalized luma and chroma.</summary>
    /// <param name="first">The first component and its alias for normalized luma.</param>
    /// <param name="second">The second component and its alias for normalized blue chroma.</param>
    /// <param name="third">The third component and its alias for normalized red chroma.</param>
    /// <param name="scale">The common conversion from source to eight-bit units.</param>
    private static void IrreversibleChunk(Span<int> first, Span<int> second, Span<int> third, float scale)
    {
        const float LumaRed = 0.299F;
        const float LumaGreen = 0.587F;
        const float LumaBlue = 0.114F;
        const float BlueChromaRed = -0.16875F;
        const float BlueChromaGreen = -0.33126F;
        const float RedChromaGreen = -0.41869F;
        const float RedChromaBlue = -0.08131F;
        const float Half = 0.5F;
        var y = MemoryMarshal.Cast<int, float>(first);
        var chromaBlue = MemoryMarshal.Cast<int, float>(second);
        var chromaRed = MemoryMarshal.Cast<int, float>(third);
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var normalized = new Vector<float>(scale);
            for (; index <= first.Length - Vector<int>.Count; index += Vector<int>.Count)
            {
                var red = Vector.ConvertToSingle(new Vector<int>(first[index..])) * normalized;
                var green = Vector.ConvertToSingle(new Vector<int>(second[index..])) * normalized;
                var blue = Vector.ConvertToSingle(new Vector<int>(third[index..])) * normalized;
                ((red * LumaRed) + (green * LumaGreen) + (blue * LumaBlue)).CopyTo(y[index..]);
                ((red * BlueChromaRed) + (green * BlueChromaGreen) + (blue * Half)).CopyTo(chromaBlue[index..]);
                ((red * Half) + (green * RedChromaGreen) + (blue * RedChromaBlue)).CopyTo(chromaRed[index..]);
            }
        }

        for (; index < first.Length; index++)
        {
            var red = first[index] * scale;
            var green = second[index] * scale;
            var blue = third[index] * scale;
            y[index] = (red * LumaRed) + (green * LumaGreen) + (blue * LumaBlue);
            chromaBlue[index] = (red * BlueChromaRed) + (green * BlueChromaGreen) + (blue * Half);
            chromaRed[index] = (red * Half) + (green * RedChromaGreen) + (blue * RedChromaBlue);
        }
    }

    /// <summary>Converts a chunk of three integer planes to double-precision luma and chroma.</summary>
    /// <param name="first">The red plane, overwritten with luma.</param>
    /// <param name="second">The green plane, overwritten with blue chroma.</param>
    /// <param name="third">The blue plane, overwritten with red chroma.</param>
    /// <param name="scale">The multiplier from native to eight-bit units.</param>
    private static void IrreversibleChunk(Span<long> first, Span<long> second, Span<long> third, double scale)
    {
        const double LumaRed = 0.299;
        const double LumaGreen = 0.587;
        const double LumaBlue = 0.114;
        const double BlueChromaRed = -0.16875;
        const double BlueChromaGreen = -0.33126;
        const double RedChromaGreen = -0.41869;
        const double RedChromaBlue = -0.08131;
        const double Half = 0.5;
        var y = MemoryMarshal.Cast<long, double>(first);
        var chromaBlue = MemoryMarshal.Cast<long, double>(second);
        var chromaRed = MemoryMarshal.Cast<long, double>(third);
        for (var index = 0; index < first.Length; index++)
        {
            var red = first[index] * scale;
            var green = second[index] * scale;
            var blue = third[index] * scale;
            y[index] = (LumaRed * red) + (LumaGreen * green) + (LumaBlue * blue);
            chromaBlue[index] = (BlueChromaRed * red) + (BlueChromaGreen * green) + (Half * blue);
            chromaRed[index] = (Half * red) + (RedChromaGreen * green) + (RedChromaBlue * blue);
        }
    }
}
