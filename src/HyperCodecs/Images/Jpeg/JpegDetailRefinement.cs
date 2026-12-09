// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes the correction bits and newly significant values of a progressive JPEG band (T.81 G.1.2.3).</summary>
internal static class JpegDetailRefinement
{
    /// <summary>The Huffman run code representing sixteen zeros.</summary>
    private const int ZeroRunSymbol = 0xF0;

    /// <summary>The number of zeros represented by that symbol, not counting old coefficients.</summary>
    private const int ZeroRunLength = 16;

    /// <summary>Writes an detail refinement block and defers any trailing end-of-band bits.</summary>
    /// <typeparam name="TSink">The Huffman symbol consumer.</typeparam>
    /// <param name="sink">The entropy or histogram sink.</param>
    /// <param name="block">The full quantised block in zigzag order.</param>
    /// <param name="masks">The significant coefficients and correction positions in this band.</param>
    /// <param name="settings">The spectral band, approximation and run limit.</param>
    /// <param name="endRun">The trailing bits from preceding blocks.</param>
    internal static void WriteBlock<TSink>(
        scoped ref TSink sink,
        scoped ReadOnlySpan<short> block,
        JpegDetailRefinementMasks masks,
        JpegProgressiveDetailSettings settings,
        scoped ref JpegDetailEndRun endRun)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var (significant, history, corrections) = masks;
        var fresh = significant & ~history;
        var start = (int)settings.Band.First;
        if (fresh != 0)
        {
            endRun.Flush(ref sink);
            do
            {
                var index = BitOperations.TrailingZeroCount(fresh);
                WriteNew(ref sink, block[index], index, start, ref history, corrections);
                start = index + 1;
                fresh &= fresh - 1;
            }
            while (fresh != 0);
        }

        if (start <= settings.Band.Last)
        {
            endRun.Delay(ref sink, settings.RunLimit, history, corrections);
        }
    }

    /// <summary>Writes zero runs, the new coefficient's sign, and correction bits in their required order.</summary>
    /// <typeparam name="TSink">The Huffman symbol consumer.</typeparam>
    /// <param name="sink">The entropy or histogram sink.</param>
    /// <param name="coefficient">The final signed coefficient.</param>
    /// <param name="index">Its zigzag position.</param>
    /// <param name="start">The first coefficient after the previously emitted symbol.</param>
    /// <param name="history">The old coefficients whose corrections have not been sent.</param>
    /// <param name="corrections">The set correction bits in the block.</param>
    private static void WriteNew<TSink>(scoped ref TSink sink, int coefficient, int index, int start, scoped ref ulong history, ulong corrections)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var before = (1UL << index) - 1;
        var old = history & before;
        var zeros = index - start - BitOperations.PopCount(old);
        while (zeros >= ZeroRunLength)
        {
            // A ZRL consumes exactly sixteen still-zero positions and only the old values before the sixteenth.
            var lastZero = SixteenthZero(before & (ulong.MaxValue << start) & ~old);
            var covered = old & (lastZero - 1);
            sink.WriteDetail(ZeroRunSymbol, 0, 0);
            JpegDetailCorrectionBits.WriteForMask(ref sink, covered, corrections);
            old &= ~covered;
            start = BitOperations.TrailingZeroCount(lastZero) + 1;
            zeros -= ZeroRunLength;
        }

        sink.WriteDetail((zeros << JpegHeader.NibbleBits) | 1, coefficient < 0 ? -1 : 1, 1);
        JpegDetailCorrectionBits.WriteForMask(ref sink, old, corrections);
        history &= ~before;
    }

    /// <summary>Finds the sixteenth set position in a zero-run mask.</summary>
    /// <param name="zeros">The remaining zero positions before a new coefficient.</param>
    /// <returns>A single bit at the position ending the ZRL.</returns>
    private static ulong SixteenthZero(ulong zeros)
    {
        if (Bmi2.X64.IsSupported)
        {
            return Bmi2.X64.ParallelBitDeposit(1UL << (ZeroRunLength - 1), zeros);
        }

        for (var index = 1; index < ZeroRunLength; index++)
        {
            zeros &= zeros - 1;
        }

        return zeros & unchecked(0UL - zeros);
    }
}
