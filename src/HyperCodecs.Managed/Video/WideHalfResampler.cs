// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Video;

/// <summary>Produces an 8-bit half-size preview by averaging fixed 2 by 2 blocks at native precision.</summary>
internal static class WideHalfResampler
{
    /// <summary>The exact downsampling factor on each axis.</summary>
    internal const int Factor = 2;

    /// <summary>The bits to drop to divide by the area of one block.</summary>
    private const int AreaShift = 2;

    /// <summary>The rounding for a sum of four samples.</summary>
    private const uint Round = 1U << (AreaShift - 1);

    /// <summary>Produces the resized preview plane without weight tables or intermediate rows.</summary>
    /// <param name="source">The tightly packed source plane.</param>
    /// <param name="target">The tightly packed target plane.</param>
    /// <param name="targetWidth">The samples in an output row.</param>
    /// <param name="shift">The extra low bits to drop when making preview bytes.</param>
    internal static void Resample(ReadOnlySpan<ushort> source, Span<byte> target, int targetWidth, int shift)
    {
        var sourceWidth = targetWidth * Factor;
        var sourceOffset = 0;
        for (var targetOffset = 0; targetOffset < target.Length; targetOffset += targetWidth)
        {
            var top = source.Slice(sourceOffset, sourceWidth);
            var bottom = source.Slice(sourceOffset + sourceWidth, sourceWidth);
            AverageRow(top, bottom, target.Slice(targetOffset, targetWidth), shift + AreaShift, Vector128.IsHardwareAccelerated);
            sourceOffset += sourceWidth * Factor;
        }
    }

    /// <summary>Reduces pairs of samples in both input rows to single output bytes.</summary>
    /// <param name="top">The upper source row.</param>
    /// <param name="bottom">The lower source row.</param>
    /// <param name="target">The normalized output row.</param>
    /// <param name="shift">The shift for division and normalization together.</param>
    /// <param name="vectorize">Whether to average full vectors of samples.</param>
    internal static void AverageRow(ReadOnlySpan<ushort> top, ReadOnlySpan<ushort> bottom, Span<byte> target, int shift, bool vectorize)
    {
        var column = vectorize ? AverageVectors(top, bottom, target, shift) : 0;
        for (; column < target.Length; column++)
        {
            var source = column * Factor;
            var sum = top[source] + top[source + 1] + bottom[source] + bottom[source + 1] + Round;
            target[column] = (byte)(sum >> shift);
        }
    }

    /// <summary>Stores a full vector of output bytes at each step.</summary>
    /// <param name="top">The upper source row.</param>
    /// <param name="bottom">The lower source row.</param>
    /// <param name="target">The output row.</param>
    /// <param name="shift">The shift for division and normalization together.</param>
    /// <returns>The first sample after the vectorized prefix.</returns>
    private static int AverageVectors(ReadOnlySpan<ushort> top, ReadOnlySpan<ushort> bottom, Span<byte> target, int shift)
    {
        var lanes = Vector128<ushort>.Count;
        var column = 0;
        for (; column <= target.Length - Vector128<byte>.Count; column += Vector128<byte>.Count)
        {
            var source = column * Factor;
            var first = AveragePairs(top, bottom, source, shift);
            source += lanes;
            var second = AveragePairs(top, bottom, source, shift);
            source += lanes;
            var third = AveragePairs(top, bottom, source, shift);
            source += lanes;
            var fourth = AveragePairs(top, bottom, source, shift);
            Vector128.Narrow(Vector128.Narrow(first, second), Vector128.Narrow(third, fourth)).CopyTo(target[column..]);
        }

        return column;
    }

    /// <summary>Computes independent rounded averages, one per 32-bit lane.</summary>
    /// <param name="top">The upper source row.</param>
    /// <param name="bottom">The lower source row.</param>
    /// <param name="source">The index of the first input sample.</param>
    /// <param name="shift">The shift for division and normalization together.</param>
    /// <returns>The rounded preview values before packing.</returns>
    private static Vector128<uint> AveragePairs(ReadOnlySpan<ushort> top, ReadOnlySpan<ushort> bottom, int source, int shift)
    {
        const int HalfLaneBits = 16;
        var upper = Vector128.Create(top[source..]).AsUInt32();
        var lower = Vector128.Create(bottom[source..]).AsUInt32();
        var mask = Vector128.Create((uint)ushort.MaxValue);
        var sum = (upper & mask) + (lower & mask) + (upper >> HalfLaneBits) + (lower >> HalfLaneBits);
        return (sum + Vector128.Create(Round)) >> shift;
    }
}
