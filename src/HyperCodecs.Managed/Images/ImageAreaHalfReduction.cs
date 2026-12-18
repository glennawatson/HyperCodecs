// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Halves stored samples by processing neighbouring pixel pairs.</summary>
internal static class ImageAreaHalfReduction
{
    /// <summary>The number of samples in a complete output row pair.</summary>
    internal const int Step = 2;

    /// <summary>The number of bits in one packed sample.</summary>
    private const int ByteBits = 8;

    /// <summary>The maximum output samples processed between cancellation checks.</summary>
    private const int BatchSamples = 4096;

    /// <summary>Halves an encoded sample raster.</summary>
    /// <param name="source">The packed source samples.</param>
    /// <param name="destination">The packed reduced samples.</param>
    /// <param name="plan">The input and output dimensions.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    internal static void Run(ReadOnlySpan<byte> source, Span<byte> destination, ImageAreaPlan plan, CancellationToken cancellationToken)
    {
        var sourcePairBytes = plan.SourceStride * Math.Min(Step, plan.Source.Height);
        var destinationStride = plan.DestinationStride;
        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rowBytes = Math.Min(source.Length, sourcePairBytes);
            ReduceRow(source[..rowBytes], destination[..destinationStride], in plan, cancellationToken);
            destination = destination[destinationStride..];
            source = source[rowBytes..];
        }
    }

    /// <summary>Averages neighbouring pairs on one or two rows.</summary>
    /// <param name="rows">The packed source rows.</param>
    /// <param name="output">The reduced row.</param>
    /// <param name="plan">The row dimensions and filter.</param>
    /// <param name="cancellationToken">Cancels long row processing.</param>
    private static void ReduceRow(ReadOnlySpan<byte> rows, Span<byte> output, in ImageAreaPlan plan, CancellationToken cancellationToken)
    {
        var stride = plan.SourceStride;
        var channels = plan.ChannelCount;
        var top = rows[..stride];
        var bottom = rows.Length == stride ? top : rows[stride..];
        var pairs = plan.Source.Width / Step;
        for (var offset = 0; offset < pairs;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(pairs - offset, BatchSamples);
            var start = offset * channels;
            var length = count * channels;
            ReducePairs(top.Slice(start * Step, length * Step), bottom.Slice(start * Step, length * Step), output.Slice(start, length), plan.Filter);
            offset += count;
        }

        if (pairs < plan.Destination.Width)
        {
            ReduceEdge(top[^channels..], bottom[^channels..], output[^channels..], plan.Filter);
        }
    }

    /// <summary>Routes complete pixel pairs to the appropriate sample kernel.</summary>
    /// <param name="top">The first row.</param>
    /// <param name="bottom">The second row, or the first again for a clipped block.</param>
    /// <param name="output">One result for each pixel pair.</param>
    /// <param name="filter">The sample arithmetic.</param>
    private static void ReducePairs(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, Span<byte> output, ImageAreaFilter filter)
    {
        switch (filter)
        {
            case ImageAreaFilter.ByteGray:
            {
                ReduceGrayPairs(top, bottom, output);
                break;
            }

            case ImageAreaFilter.BytePacked:
            {
                ImageAreaHalfPacked.ReducePairs(top, bottom, output);
                break;
            }

            default:
            {
                ImageAreaEncodedColor.ReduceRedGreenBlueAlphaPairs(top, bottom, output);
                break;
            }
        }
    }

    /// <summary>Averages the one or two samples at a clipped right edge.</summary>
    /// <param name="top">The last pixel in the first row.</param>
    /// <param name="bottom">The last pixel in the second row.</param>
    /// <param name="output">The last destination pixel.</param>
    /// <param name="filter">The sample arithmetic.</param>
    private static void ReduceEdge(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, Span<byte> output, ImageAreaFilter filter)
    {
        if (filter == ImageAreaFilter.ByteRedGreenBlueAlpha)
        {
            ImageAreaEncodedColor.ReduceRedGreenBlueAlphaEdge(top, bottom, output);
            return;
        }

        for (var channel = 0; channel < output.Length; channel++)
        {
            output[channel] = (byte)((top[channel] + bottom[channel] + 1) / Step);
        }
    }

    /// <summary>Computes complete gray pairs with a SIMD loop and scalar tail.</summary>
    /// <param name="top">The first row.</param>
    /// <param name="bottom">The second row, or the first again for a clipped block.</param>
    /// <param name="output">One result for each pair of columns.</param>
    private static void ReduceGrayPairs(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, Span<byte> output)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var laneCount = Vector128<byte>.Count;
            var first = MemoryMarshal.Cast<byte, Vector128<byte>>(top);
            var second = MemoryMarshal.Cast<byte, Vector128<byte>>(bottom);
            var vectors = MemoryMarshal.Cast<byte, Vector128<byte>>(output);
            while (index < vectors.Length)
            {
                var left = index * Step;
                var low = AveragePairs(first[left], second[left]);
                var high = AveragePairs(first[left + 1], second[left + 1]);
                vectors[index] = Vector128.Narrow(low, high);
                index++;
            }

            index *= laneCount;
        }

        const int Samples = Step * Step;
        for (; index < output.Length; index++)
        {
            var left = index * Step;
            output[index] = (byte)((top[left] + top[left + 1] + bottom[left] + bottom[left + 1] + Step) / Samples);
        }
    }

    /// <summary>Adds horizontal pairs from both rows, then rounds their mean.</summary>
    /// <param name="top">The even and odd samples of the first row.</param>
    /// <param name="bottom">The even and odd samples of the second row.</param>
    /// <returns>The averages in unsigned sixteen-bit lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> AveragePairs(Vector128<byte> top, Vector128<byte> bottom)
    {
        var mask = Vector128.Create((ushort)byte.MaxValue);
        var packedTop = top.AsUInt16();
        var packedBottom = bottom.AsUInt16();
        var low = (packedTop & mask) + (packedBottom & mask);
        var high = (packedTop >> ByteBits) + (packedBottom >> ByteBits);
        return (low + high + Vector128.Create((ushort)Step)) >> Step;
    }
}
