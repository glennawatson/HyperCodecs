// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Images;

/// <summary>Writes PDF's tagged byte filters as defined by PNG (2003), section 9.</summary>
internal static class PdfPngPrediction
{
    /// <summary>Writes one filter tag and the differences for each row.</summary>
    /// <param name="samples">The original rows.</param>
    /// <param name="destination">Receives the tagged rows.</param>
    /// <param name="layout">The validated row and pixel lengths.</param>
    /// <param name="predictor">The fixed PNG filter or per-row selection.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Encode(ReadOnlySpan<byte> samples, Span<byte> destination, PdfPredictorLayout layout, PdfImagePredictor predictor, CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> above = [];
        var code = (byte)(predictor - PdfImagePredictor.PngNone);
        while (!samples.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = samples[..layout.RowBytes];
            var target = destination.Slice(1, layout.RowBytes);
            if (predictor == PdfImagePredictor.PngOptimum)
            {
                destination[0] = SelectFilter(row, above, target, layout.PixelBytes);
            }
            else
            {
                destination[0] = code;
                WriteFilter(code, row, above, target, layout.PixelBytes);
            }

            above = row;
            samples = samples[layout.RowBytes..];
            destination = destination[layout.EncodedRowBytes..];
        }
    }

    /// <summary>Chooses a filter by PNG's sum-of-absolute-signed-differences heuristic.</summary>
    /// <param name="row">The original row.</param>
    /// <param name="above">The preceding original row.</param>
    /// <param name="target">Used to score the candidates and retain the winning differences.</param>
    /// <param name="stride">The byte distance to the left predictor.</param>
    /// <returns>The tag of the chosen filter.</returns>
    private static byte SelectFilter(ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, Span<byte> target, int stride)
    {
        var bestScore = Score(row);
        byte best = 0;
        byte lastWritten = 0;
        for (var candidate = PngWriteFilters.Sub; candidate <= PngWriteFilters.Paeth && bestScore != 0; candidate++)
        {
            // On the first row Up equals None and Paeth equals Sub.
            if (above.IsEmpty && candidate is PngWriteFilters.Up or PngWriteFilters.Paeth)
            {
                continue;
            }

            WriteFilter(candidate, row, above, target, stride);
            lastWritten = candidate;
            var score = Score(target);
            if (score >= bestScore)
            {
                continue;
            }

            bestScore = score;
            best = candidate;
        }

        if (best == 0 || best != lastWritten)
        {
            WriteFilter(best, row, above, target, stride);
        }

        return best;
    }

    /// <summary>Writes the differences for a known PNG filter.</summary>
    /// <param name="code">The filter tag.</param>
    /// <param name="row">The original row.</param>
    /// <param name="above">The preceding original row, if any.</param>
    /// <param name="target">Receives the differences.</param>
    /// <param name="stride">The byte distance to the left predictor.</param>
    private static void WriteFilter(byte code, ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, Span<byte> target, int stride)
    {
        var vectorize = Vector128.IsHardwareAccelerated;
        switch (code)
        {
            case PngWriteFilters.Sub:
            {
                PngWriteFilters.Filter(row, [], 0, target, stride, vectorize);
                break;
            }

            case PngWriteFilters.Up when !above.IsEmpty:
            {
                ImageByteDifference.Write(row, above, target, vectorize);
                break;
            }

            case PngWriteFilters.Average:
            {
                PngWriteFilters.FilterAverage(row, above, target, stride);
                break;
            }

            case PngWriteFilters.Paeth:
            {
                PngWriteFilters.Filter(row, above, 0, target, stride, vectorize);
                break;
            }

            default:
            {
                row.CopyTo(target);
                break;
            }
        }
    }

    /// <summary>Sums the absolute values of the signed filter differences.</summary>
    /// <param name="bytes">The filtered bytes.</param>
    /// <returns>A score where smaller differences give a lower result.</returns>
    private static long Score(ReadOnlySpan<byte> bytes)
    {
        var index = 0;
        long sum = 0;
        if (Avx2.IsSupported)
        {
            sum = ScoreAvx2(bytes, out index);
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            ref var start = ref MemoryMarshal.GetReference(bytes);
            for (; index <= bytes.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var values = Vector128.Abs(Vector128.LoadUnsafe(ref start, (nuint)index).AsSByte()).AsByte();
                sum += Vector128.Sum(Vector128.WidenLower(values) + Vector128.WidenUpper(values));
            }
        }

        for (; index < bytes.Length; index++)
        {
            sum += Math.Abs((int)unchecked((sbyte)bytes[index]));
        }

        return sum;
    }

    /// <summary>Accumulates signed-byte magnitudes in four wide lanes and only reduces once.</summary>
    /// <param name="bytes">The filtered bytes.</param>
    /// <param name="index">Receives the first byte not included in the vector sum.</param>
    /// <returns>The sum over complete vectors.</returns>
    private static long ScoreAvx2(ReadOnlySpan<byte> bytes, out int index)
    {
        ref var start = ref MemoryMarshal.GetReference(bytes);
        var width = Vector256<byte>.Count;
        var totals = Vector256<ulong>.Zero;
        for (index = 0; index <= bytes.Length - width; index += width)
        {
            var values = Vector256.Abs(Vector256.LoadUnsafe(ref start, (nuint)index).AsSByte()).AsByte();
            totals += Avx2.SumAbsoluteDifferences(values, Vector256<byte>.Zero).AsUInt64();
        }

        return (long)Vector256.Sum(totals);
    }
}
