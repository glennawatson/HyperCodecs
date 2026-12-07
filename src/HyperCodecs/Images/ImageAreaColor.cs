// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images;

/// <summary>Averages sRGB colour in linear light, weighted by opacity.</summary>
internal static class ImageAreaColor
{
    /// <summary>The last colour byte.</summary>
    private const int LastColor = ImageSize.PixelBytes - 2;

    /// <summary>The opacity byte in either packed colour layout.</summary>
    private const int AlphaIndex = ImageSize.PixelBytes - 1;

    /// <summary>The maximum bytes processed before checking cancellation.</summary>
    private const int BatchBytes = 16_384;

    /// <summary>The rounding offset for division by the maximum byte value.</summary>
    private const uint ByteRounding = byte.MaxValue / 2;

    /// <summary>Reduces a block to one pixel in the same representation.</summary>
    /// <param name="source">Packed pixels starting at the block.</param>
    /// <param name="output">The reduced pixel.</param>
    /// <param name="block">The block dimensions and source stride.</param>
    /// <param name="associated">Whether the source and output use premultiplied channels.</param>
    /// <param name="cancellationToken">Cancels reading large blocks.</param>
    internal static void Reduce(ReadOnlySpan<byte> source, Span<byte> output, ImageAreaBlock block, bool associated, CancellationToken cancellationToken)
    {
        var totals = Vector256<ulong>.Zero;
        var rowBytes = block.Width * ImageSize.PixelBytes;
        for (var y = 0; y < block.Height; y++)
        {
            var row = source.Slice(y * block.Stride, rowBytes);
            while (!row.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var length = Math.Min(row.Length, BatchBytes);
                totals = AddRow(row[..length], totals, associated);
                row = row[length..];
            }
        }

        Store(totals, (uint)block.Count, output, associated);
    }

    /// <summary>Accumulates weighted linear-light samples and opacity in four lanes.</summary>
    /// <param name="row">The packed row segment.</param>
    /// <param name="totals">The running channel and opacity sums.</param>
    /// <param name="associated">Whether the source colour is premultiplied.</param>
    /// <returns>The updated sums.</returns>
    private static Vector256<ulong> AddRow(ReadOnlySpan<byte> row, Vector256<ulong> totals, bool associated)
    {
        var straight = ImageAreaSrgb.Straight;
        for (var offset = 0; offset < row.Length; offset += ImageSize.PixelBytes)
        {
            var alpha = row[offset + AlphaIndex];
            if (alpha == 0)
            {
                continue;
            }

            var first = row[offset];
            var middle = row[offset + 1];
            var last = row[offset + LastColor];
            if (associated)
            {
                var weighted = ImageAreaSrgb.Associated(alpha);
                totals += Vector256.Create((ulong)weighted[first], weighted[middle], weighted[last], alpha);
            }
            else
            {
                totals += Vector256.Create((ulong)(straight[first] * alpha), straight[middle] * alpha, straight[last] * alpha, alpha);
            }
        }

        return totals;
    }

    /// <summary>Normalizes and stores the reduced pixel.</summary>
    /// <param name="totals">The colour and opacity sums.</param>
    /// <param name="count">The number of source pixels, including transparent ones.</param>
    /// <param name="output">The reduced pixel.</param>
    /// <param name="associated">Whether the output uses premultiplied channels.</param>
    private static void Store(Vector256<ulong> totals, uint count, Span<byte> output, bool associated)
    {
        var totalAlpha = totals.GetElement(AlphaIndex);
        var alpha = (uint)((totalAlpha + (count >> 1)) / count);
        if (alpha == 0)
        {
            output.Clear();
            return;
        }

        var inverse = 1.0 / (totalAlpha * (double)ImageAreaSrgb.LinearMaximum);
        for (var index = 0; index < AlphaIndex; index++)
        {
            var sample = IccSrgbTransfer.Encode(totals.GetElement(index) * inverse);
            output[index] = associated ? (byte)(((sample * alpha) + ByteRounding) / byte.MaxValue) : sample;
        }

        output[AlphaIndex] = (byte)alpha;
    }
}
