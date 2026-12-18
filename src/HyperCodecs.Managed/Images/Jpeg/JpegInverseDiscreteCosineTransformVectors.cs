// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;
using static HyperCodecs.Images.Jpeg.JpegInverseDiscreteCosineTransform;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Applies the separable T.81 A.3.3 inverse transform four lanes at a time.</summary>
internal static class JpegInverseDiscreteCosineTransformVectors
{
    /// <summary>The side of a frequency block.</summary>
    private const int Side = JpegDiscreteCosineTransformOrder.Side;

    /// <summary>The number of samples in each half of a row.</summary>
    private const int HalfSide = Side / 2;

    /// <summary>Reconstructs a nonconstant quantised block and writes its exact eight-pixel rows.</summary>
    /// <param name="coefficients">The coefficients in natural row order.</param>
    /// <param name="quantisation">The corresponding quantisation steps.</param>
    /// <param name="output">The block's first pixel in the padded sample plane.</param>
    /// <param name="stride">The sample plane's row stride.</param>
    /// <param name="midpoint">The unsigned midpoint at the coded precision.</param>
    /// <param name="maximum">The upper bound at the coded precision.</param>
    internal static void Write(ReadOnlySpan<int> coefficients, ReadOnlySpan<ushort> quantisation, Span<byte> output, int stride, int midpoint, int maximum)
    {
        Span<Vector128<float>> left = stackalloc Vector128<float>[Side];
        Span<Vector128<float>> right = stackalloc Vector128<float>[Side];
        Dequantise(coefficients, quantisation, left, right);
        Transform(left[..HalfSide], left[HalfSide..]);
        Transform(right[..HalfSide], right[HalfSide..]);

        var limits = new SampleLimits(Vector128.Create((float)midpoint), Vector128.Create((float)maximum), maximum != byte.MaxValue);
        for (var row = 0; row < Side; row += HalfSide)
        {
            var lowRows = left.Slice(row, HalfSide);
            var highRows = right.Slice(row, HalfSide);
            Transpose(lowRows);
            Transpose(highRows);
            Transform(lowRows, highRows);
            Transpose(lowRows);
            Transpose(highRows);
            StoreRows(lowRows, highRows, output[(row * stride)..], stride, limits);
        }
    }

    /// <summary>Widen-multiplies natural-order coefficients into the two halves of each row.</summary>
    /// <param name="coefficients">The quantised frequency block.</param>
    /// <param name="quantisation">The multiplication steps.</param>
    /// <param name="left">The first four lanes in each row.</param>
    /// <param name="right">The last four lanes in each row.</param>
    private static void Dequantise(ReadOnlySpan<int> coefficients, ReadOnlySpan<ushort> quantisation, Span<Vector128<float>> left, Span<Vector128<float>> right)
    {
        for (var row = 0; row < Side; row++)
        {
            var offset = row * Side;
            var steps = Vector128.Create(quantisation.Slice(offset, Side));
            var low = Vector128.ConvertToSingle(Vector128.Create(coefficients.Slice(offset, HalfSide)));
            var high = Vector128.ConvertToSingle(Vector128.Create(coefficients.Slice(offset + HalfSide, HalfSide)));
            left[row] = low * Vector128.ConvertToSingle(Vector128.WidenLower(steps).AsInt32());
            right[row] = high * Vector128.ConvertToSingle(Vector128.WidenUpper(steps).AsInt32());
        }
    }

    /// <summary>Combines the even and odd frequencies of four parallel inverse transforms.</summary>
    /// <param name="lower">The first four input frequencies, replaced by the first samples.</param>
    /// <param name="upper">The last four input frequencies, replaced by the last samples.</param>
    private static void Transform(Span<Vector128<float>> lower, Span<Vector128<float>> upper)
    {
        const int Two = 2;
        const int Three = 3;
        var frequency2 = lower[Two];
        var frequency6 = upper[Two];
        var sum04 = (lower[0] + upper[0]) * Cosine4;
        var difference04 = (lower[0] - upper[0]) * Cosine4;
        var rotate26 = (frequency2 * Cosine2) + (frequency6 * Cosine6);
        var rotate62 = (frequency2 * Cosine6) - (frequency6 * Cosine2);
        var frequency1 = lower[1];
        var frequency3 = lower[Three];
        var frequency5 = upper[1];
        var frequency7 = upper[Three];

        // Mirroring a spatial sample keeps every even-frequency term and negates every odd-frequency term.
        var odd0 = ((frequency1 * Cosine1) + (frequency3 * Cosine3)) + ((frequency5 * Cosine5) + (frequency7 * Cosine7));
        WritePair(lower, upper, 0, sum04 + rotate26, odd0);
        var odd1 = ((frequency1 * Cosine3) - (frequency3 * Cosine7)) - ((frequency5 * Cosine1) + (frequency7 * Cosine5));
        WritePair(lower, upper, 1, difference04 + rotate62, odd1);
        var odd2 = ((frequency1 * Cosine5) - (frequency3 * Cosine1)) + ((frequency5 * Cosine7) + (frequency7 * Cosine3));
        WritePair(lower, upper, Two, difference04 - rotate62, odd2);
        var odd3 = ((frequency1 * Cosine7) - (frequency3 * Cosine5)) + ((frequency5 * Cosine3) - (frequency7 * Cosine1));
        WritePair(lower, upper, Three, sum04 - rotate26, odd3);
    }

    /// <summary>Writes a mirrored pair of sample vectors from the same frequency sums.</summary>
    /// <param name="lower">The first four sample vectors.</param>
    /// <param name="upper">The last four sample vectors.</param>
    /// <param name="index">The first sample position.</param>
    /// <param name="even">The even-frequency contribution.</param>
    /// <param name="odd">The odd-frequency contribution.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WritePair(Span<Vector128<float>> lower, Span<Vector128<float>> upper, int index, Vector128<float> even, Vector128<float> odd)
    {
        lower[index] = even + odd;
        upper[HalfSide - 1 - index] = even - odd;
    }

    /// <summary>Transposes one four-by-four quadrant between transform axes.</summary>
    /// <param name="vectors">Four vectors of four lanes, transposed in place.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose(Span<Vector128<float>> vectors)
    {
        const int Third = 2;
        const int Fourth = 3;
        var first = vectors[0].AsByte();
        var second = vectors[1].AsByte();
        var third = vectors[Third].AsByte();
        var fourth = vectors[Fourth].AsByte();
        var firstLow = VectorZip.LowerDoubleWords(first, second).AsSingle();
        var lastLow = VectorZip.LowerDoubleWords(third, fourth).AsSingle();
        var firstHigh = VectorZip.UpperDoubleWords(first, second).AsSingle();
        var lastHigh = VectorZip.UpperDoubleWords(third, fourth).AsSingle();
        vectors[0] = VectorZip.LowerPairs(firstLow, lastLow);
        vectors[1] = VectorZip.UpperPairs(firstLow, lastLow);
        vectors[Third] = VectorZip.LowerPairs(firstHigh, lastHigh);
        vectors[Fourth] = VectorZip.UpperPairs(firstHigh, lastHigh);
    }

    /// <summary>Rounds and packs the reconstructed output rows without writing past their eight pixels.</summary>
    /// <param name="left">Four left halves.</param>
    /// <param name="right">Four right halves.</param>
    /// <param name="destination">The output plane at the start of the first row.</param>
    /// <param name="stride">The output plane stride.</param>
    /// <param name="limits">The sample conversion parameters.</param>
    private static void StoreRows(ReadOnlySpan<Vector128<float>> left, ReadOnlySpan<Vector128<float>> right, Span<byte> destination, int stride, in SampleLimits limits)
    {
        for (var row = 0; row < left.Length; row++)
        {
            var low = Normalize(left[row], limits);
            var high = Normalize(right[row], limits);
            var words = Vector128.Narrow(low, high);
            Vector128.Narrow(words, Vector128<ushort>.Zero).GetLower().CopyTo(destination.Slice(row * stride, Side));
        }
    }

    /// <summary>Restores the sample level and maps twelve-bit samples to the nearest output byte.</summary>
    /// <param name="values">Four centered spatial values.</param>
    /// <param name="limits">The sample conversion parameters.</param>
    /// <returns>Four unsigned eight-bit sample values in 32-bit lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Normalize(Vector128<float> values, in SampleLimits limits)
    {
        var shifted = (values + limits.Midpoint) + Vector128.Create(RoundingBias);
        var sample = Vector128.ConvertToInt32Native(Vector128.Clamp(shifted, Vector128<float>.Zero, limits.Maximum));
        if (!limits.Scale)
        {
            return sample.AsUInt32();
        }

        var bias = Vector128.ConvertToInt32Native(limits.Maximum) >> 1;

        // The rounded numerator fits exactly in float, and a non-integer quotient is at least 1/4095 from an integer.
        var scaled = Vector128.ConvertToSingle((sample * byte.MaxValue) + bias) / limits.Maximum;
        return Vector128.ConvertToInt32Native(scaled).AsUInt32();
    }

    /// <summary>Holds the vector level shift and coded-precision clamp.</summary>
    /// <param name="Midpoint">The unsigned coded sample midpoint.</param>
    /// <param name="Maximum">The largest coded sample.</param>
    /// <param name="Scale">Whether to rescale the coded sample to eight bits.</param>
    private readonly record struct SampleLimits(Vector128<float> Midpoint, Vector128<float> Maximum, bool Scale);
}
