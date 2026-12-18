// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Codes the initial and refinement scans for average coefficients (T.81 G.1.2.1).</summary>
internal static class JpegProgressiveAverage
{
    /// <summary>Visits the average coefficient of each block, including dummy edge blocks.</summary>
    /// <typeparam name="TSink">The Huffman symbol consumer.</typeparam>
    /// <param name="sink">The entropy or histogram sink.</param>
    /// <param name="source">The frame in interleaved order.</param>
    /// <param name="components">The component offsets and table pairs.</param>
    /// <param name="approximation">The current average point transform.</param>
    /// <param name="interval">The restart interval in interleaved minimum coded units.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Scan<TSink>(
        scoped ref TSink sink,
        JpegProgressiveBuffer source,
        scoped ReadOnlySpan<JpegProgressiveComponent> components,
        JpegSuccessiveApproximation approximation,
        int interval,
        CancellationToken cancellationToken)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var layout = source.Layout;
        var restarts = new JpegProgressiveInterval(interval, layout.Columns * layout.Rows);
        Span<int> predictors = stackalloc int[JpegEncoderSampling.InkComponents];
        predictors.Clear();
        for (var y = 0; y < layout.Rows; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = source.Row(y);
            for (var offset = 0; offset < row.Length; offset += layout.UnitSamples)
            {
                var unit = row.Slice(offset, layout.UnitSamples);
                if (approximation.High == 0)
                {
                    WriteUnit(ref sink, unit, components, predictors, approximation.Low);
                }
                else
                {
                    WriteRefinement(ref sink, unit, approximation.Low);
                }

                if (!restarts.Advance())
                {
                    continue;
                }

                restarts.Restart(ref sink);
                predictors.Clear();
            }
        }
    }

    /// <summary>Writes the average terms of one coding unit in frame component order.</summary>
    /// <typeparam name="TSink">The Huffman symbol consumer.</typeparam>
    /// <param name="sink">The entropy or histogram sink.</param>
    /// <param name="unit">The quantised blocks of one interleaved minimum coded unit.</param>
    /// <param name="components">The component offsets and table pairs.</param>
    /// <param name="predictors">The current component average predictors.</param>
    /// <param name="shift">The arithmetic point transform (T.81 A.4).</param>
    private static void WriteUnit<TSink>(
        scoped ref TSink sink,
        scoped ReadOnlySpan<short> unit,
        scoped ReadOnlySpan<JpegProgressiveComponent> components,
        scoped Span<int> predictors,
        int shift)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        for (var index = 0; index < components.Length; index++)
        {
            var component = components[index];
            var end = component.Offset + component.UnitSamples;
            for (var offset = component.Offset; offset < end; offset += JpegDiscreteCosineTransformOrder.Coefficients)
            {
                JpegEncoderBlock.WriteAverage(ref sink, unit[offset] >> shift, component.Pair, ref predictors[index]);
            }
        }
    }

    /// <summary>Packs one uncoded low-order average bit per block, in interleave order.</summary>
    /// <typeparam name="TSink">The entropy bit consumer.</typeparam>
    /// <param name="sink">The entropy output for this scan.</param>
    /// <param name="unit">The MCU's quantised blocks in zigzag order.</param>
    /// <param name="shift">The position of the next average bit.</param>
    private static void WriteRefinement<TSink>(scoped ref TSink sink, scoped ReadOnlySpan<short> unit, int shift)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var bits = 0U;
        for (var offset = 0; offset < unit.Length; offset += JpegDiscreteCosineTransformOrder.Coefficients)
        {
            bits = (bits << 1) | ((uint)(unit[offset] >> shift) & 1U);
        }

        sink.WriteBits(bits, unit.Length / JpegDiscreteCosineTransformOrder.Coefficients);
    }
}
