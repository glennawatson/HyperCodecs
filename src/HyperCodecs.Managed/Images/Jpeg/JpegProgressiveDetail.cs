// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Codes progressive detail bands and end-of-band runs (T.81 G.1.2.2).</summary>
internal static class JpegProgressiveDetail
{
    /// <summary>The longest end-of-band run allowed by Huffman coding.</summary>
    internal const int LongestRun = short.MaxValue;

    /// <summary>Writes the successive initial bands in non-interleaved block raster order.</summary>
    /// <typeparam name="TSink">The symbol consumer.</typeparam>
    /// <param name="sink">The selected entropy or histogram sink.</param>
    /// <param name="source">The frame in interleaved minimum coded unit order.</param>
    /// <param name="component">The component's unpadded scan layout.</param>
    /// <param name="settings">The spectral band and run limits.</param>
    /// <param name="cancellationToken">Cancels between block rows.</param>
    internal static void Scan<TSink>(
        scoped ref TSink sink,
        JpegProgressiveBuffer source,
        JpegProgressiveComponent component,
        JpegProgressiveDetailSettings settings,
        CancellationToken cancellationToken)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var restarts = new JpegProgressiveInterval(settings.Interval, component.Columns * component.Rows);
        var sourceStride = source.Layout.UnitSamples;
        JpegDetailEndRun endRun = default;
        sink.SelectDetail(component.Pair);
        for (var y = 0; y < component.Rows; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var unitRow = Math.DivRem(y, component.Vertical, out var within);
            var row = source.Row(unitRow)[(component.Offset + (within * component.RowSamples))..];
            ScanRow(ref sink, row, component, settings, sourceStride, ref restarts, ref endRun);
        }

        endRun.Flush(ref sink);
    }

    /// <summary>Visits the visible blocks of one component row and skips the other components.</summary>
    /// <typeparam name="TSink">The symbol consumer.</typeparam>
    /// <param name="sink">The selected entropy or histogram sink.</param>
    /// <param name="row">The first component block of each minimum coded unit in this row at fixed spacing.</param>
    /// <param name="component">The non-interleaved block geometry.</param>
    /// <param name="settings">The spectral band and run limits.</param>
    /// <param name="stride">The number of coefficients from one interleaved minimum coded unit to the next.</param>
    /// <param name="restarts">The scan's restart schedule.</param>
    /// <param name="endRun">The pending end-of-band symbols and corrections.</param>
    private static void ScanRow<TSink>(
        scoped ref TSink sink,
        scoped ReadOnlySpan<short> row,
        JpegProgressiveComponent component,
        JpegProgressiveDetailSettings settings,
        int stride,
        scoped ref JpegProgressiveInterval restarts,
        scoped ref JpegDetailEndRun endRun)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        var band = settings.Band;
        var mask = band.Mask;
        var offset = 0;
        for (var x = 0; x < component.Columns; x += component.Horizontal)
        {
            var count = Math.Min(component.Horizontal, component.Columns - x);
            for (var block = 0; block < count; block++)
            {
                var coefficients = row.Slice(offset + (block * Block), Block);
                var masks = band.Approximation == default
                    ? new JpegDetailRefinementMasks(JpegProgressiveDetailMask.Nonzero(coefficients, band.Last) & mask, 0, 0)
                    : JpegDetailRefinementMasks.Classify(coefficients, band);
                if (band.Approximation.High == 0)
                {
                    WriteBlock(ref sink, coefficients, masks.Significant, settings, ref endRun);
                }
                else
                {
                    JpegDetailRefinement.WriteBlock(ref sink, coefficients, masks, settings, ref endRun);
                }

                if (!restarts.Advance())
                {
                    continue;
                }

                endRun.Flush(ref sink);
                restarts.Restart(ref sink);
            }

            offset += stride;
        }
    }

    /// <summary>Writes nonzero coefficients and defers a trailing run across blocks.</summary>
    /// <typeparam name="TSink">The symbol consumer.</typeparam>
    /// <param name="sink">The active Huffman consumer.</param>
    /// <param name="block">The complete block in zigzag order.</param>
    /// <param name="nonzero">The mask of nonzero coefficients in the band.</param>
    /// <param name="settings">The band endpoints and EOB run limit.</param>
    /// <param name="endRun">The pending end-of-band symbols.</param>
    private static void WriteBlock<TSink>(
        scoped ref TSink sink,
        scoped ReadOnlySpan<short> block,
        ulong nonzero,
        JpegProgressiveDetailSettings settings,
        scoped ref JpegDetailEndRun endRun)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var band = settings.Band;
        var shift = band.Approximation.Low;
        var previous = band.First - 1;
        if (nonzero != 0)
        {
            endRun.Flush(ref sink);
            do
            {
                var index = BitOperations.TrailingZeroCount(nonzero);
                JpegEncoderBlock.WriteDetailValue(ref sink, PointTransform(block[index], shift), index - previous - 1);
                previous = index;
                nonzero &= nonzero - 1;
            }
            while (nonzero != 0);
        }

        if (previous != band.Last)
        {
            endRun.Delay(ref sink, settings.RunLimit, 0, 0);
        }
    }

    /// <summary>Divides a signed detail coefficient toward zero (T.81 A.4).</summary>
    /// <param name="value">The full precision coefficient.</param>
    /// <param name="shift">The number of bits omitted by this scan.</param>
    /// <returns>The truncated signed value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int PointTransform(int value, int shift)
    {
        const int Sign = (sizeof(int) * 8) - 1;
        return (value + ((value >> Sign) & ((1 << shift) - 1))) >> shift;
    }
}
