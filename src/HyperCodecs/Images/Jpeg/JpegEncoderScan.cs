// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes baseline data units in scan and component order (T.81 A.2 and F.1).</summary>
internal static class JpegEncoderScan
{
    /// <summary>The scratch length used to batch scan bytes before writing them to the destination.</summary>
    internal const int EntropyBufferBytes = 512;

    /// <summary>Writes the interleaved color scan or single-component grayscale scan.</summary>
    /// <typeparam name="TWriter">The destination of the packed bytes.</typeparam>
    /// <param name="raster">The source pixels and frame geometry.</param>
    /// <param name="factors">The luminance and any chrominance quantisation factors.</param>
    /// <param name="codes">The canonical average and detail codes in table order.</param>
    /// <param name="restartInterval">The number of coded units per interval, or zero to disable restarts.</param>
    /// <param name="destination">The output positioned at the start of the scan.</param>
    /// <param name="cancellationToken">Cancels between coding-unit rows.</param>
    internal static void Write<TWriter>(
        JpegEncoderRaster raster,
        ReadOnlySpan<float> factors,
        ReadOnlySpan<uint> codes,
        int restartInterval,
        TWriter destination,
        CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        Span<byte> entropy = stackalloc byte[EntropyBufferBytes];
        var sink = new JpegHuffmanBitSink<TWriter>(new(destination, entropy), codes);
        Visit(ref sink, raster, factors, restartInterval, cancellationToken);
        sink.Finish();
    }

    /// <summary>Counts exactly the Huffman symbols that the sequential writer will produce.</summary>
    /// <param name="raster">The source pixels and frame geometry.</param>
    /// <param name="factors">The luminance and any chrominance quantisation factors.</param>
    /// <param name="restartInterval">The number of coded units per interval, or zero.</param>
    /// <param name="frequencies">The destination for all table histograms.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Count(
        JpegEncoderRaster raster,
        ReadOnlySpan<float> factors,
        int restartInterval,
        Span<uint> frequencies,
        CancellationToken cancellationToken)
    {
        frequencies.Clear();
        var sink = new JpegHuffmanFrequencySink(frequencies);
        Visit(ref sink, raster, factors, restartInterval, cancellationToken);
    }

    /// <summary>Visits the scan in minimum coded unit, component and block order.</summary>
    /// <typeparam name="TSink">The consumer of the scan symbols.</typeparam>
    /// <param name="sink">The operation on each Huffman symbol and restart boundary.</param>
    /// <param name="raster">The source pixels and frame geometry.</param>
    /// <param name="factors">The luminance and any chrominance quantisation factors.</param>
    /// <param name="restartInterval">The number of coded units per interval, or zero.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Visit<TSink>(
        scoped ref TSink sink,
        JpegEncoderRaster raster,
        ReadOnlySpan<float> factors,
        int restartInterval,
        CancellationToken cancellationToken)
        where TSink : struct, IJpegEncoderBlockSink, allows ref struct
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        Span<float> samples = stackalloc float[JpegEncoderSampling.InkComponents * Block];
        Span<float> chroma = stackalloc float[JpegEncoderTables.TablePairs * Block];
        Span<int> coefficients = stackalloc int[Block];
        Span<int> predictors = stackalloc int[JpegEncoderSampling.InkComponents];
        predictors.Clear();
        var buffers = new JpegEncoderScanBuffers(samples, chroma, coefficients, predictors, factors);
        WriteRows(ref sink, raster, buffers, restartInterval, cancellationToken);
    }

    /// <summary>Writes each uninterrupted run of coded units without a restart check inside the run.</summary>
    /// <typeparam name="TSink">The consumer of the scan symbols.</typeparam>
    /// <param name="sink">The operation on each Huffman symbol and restart boundary.</param>
    /// <param name="raster">The input raster and scan sampling.</param>
    /// <param name="buffers">The shared scan scratch and component predictors.</param>
    /// <param name="restartInterval">The number of coded units per interval, or zero.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WriteRows<TSink>(
        scoped ref TSink sink,
        scoped JpegEncoderRaster raster,
        scoped JpegEncoderScanBuffers buffers,
        int restartInterval,
        CancellationToken cancellationToken)
        where TSink : struct, IJpegEncoderBlockSink, allows ref struct
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        const int RestartMask = JpegMarker.DefineRestart7 - JpegMarker.DefineRestart0;
        var unitWidth = raster.Sampling.Horizontal * Side;
        var unitHeight = raster.Sampling.Vertical * Side;
        var unitsPerRow = ((raster.CodedSize.Width - 1) / unitWidth) + 1;
        var nextRestart = restartInterval == 0 ? int.MaxValue : restartInterval;
        var marker = 0;
        for (var y = 0; y < raster.CodedSize.Height; y += unitHeight)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var unitsLeft = unitsPerRow;
            var x = 0;
            while (unitsLeft > 0)
            {
                var run = Math.Min(unitsLeft, nextRestart);
                var end = x + (run * unitWidth);
                for (; x < end; x += unitWidth)
                {
                    WriteUnit(ref sink, raster, buffers, x, y);
                }

                unitsLeft -= run;
                nextRestart -= run;
                if (nextRestart != 0 || (unitsLeft == 0 && y + unitHeight >= raster.CodedSize.Height))
                {
                    continue;
                }

                sink.Restart(marker);
                buffers.Predictors.Clear();
                marker = (marker + 1) & RestartMask;
                nextRestart = restartInterval;
            }
        }
    }

    /// <summary>Writes a single coding unit with the requested component sampling.</summary>
    /// <typeparam name="TSink">The consumer of the scan symbols.</typeparam>
    /// <param name="sink">The operation on each Huffman symbol.</param>
    /// <param name="raster">The source pixels and frame geometry.</param>
    /// <param name="buffers">The scratch blocks and retained average predictors.</param>
    /// <param name="left">The first column of the unit.</param>
    /// <param name="top">The first row of the unit.</param>
    private static void WriteUnit<TSink>(scoped ref TSink sink, scoped JpegEncoderRaster raster, scoped JpegEncoderScanBuffers buffers, int left, int top)
        where TSink : struct, IJpegEncoderBlockSink, allows ref struct
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        if (raster.Sampling.Components == 1)
        {
            var luma = buffers.Samples[..Block];
            JpegEncoderGray.ReadBlock(raster, left, top, luma);
            WriteBlock(ref sink, buffers, luma, 0, 0);
            return;
        }

        if (raster.Sampling.Horizontal != 1)
        {
            WriteSubsampledUnit(ref sink, raster, buffers, left, top);
            return;
        }

        ReadFullUnit(raster, left, top, buffers.Samples);
        for (var component = 0; component < raster.Sampling.Components; component++)
        {
            WriteBlock(ref sink, buffers, buffers.Samples.Slice(component * Block, Block), component, raster.Sampling.TablePair(component));
        }
    }

    /// <summary>Reads one full-resolution block for each color component.</summary>
    /// <param name="raster">The packed input and frame layout.</param>
    /// <param name="left">The first column of the unit.</param>
    /// <param name="top">The first row of the unit.</param>
    /// <param name="samples">The output planes in scan order.</param>
    private static void ReadFullUnit(JpegEncoderRaster raster, int left, int top, Span<float> samples)
    {
        const int BlackOffset = JpegEncoderSampling.BlackComponent * JpegDiscreteCosineTransformOrder.Coefficients;
        if (raster.Sampling.Color == JpegColor.AdobeCyanMagentaYellowBlack)
        {
            JpegEncoderInk.ReadBlock(raster, left, top, samples);
            return;
        }

        JpegEncoderColours.ReadBlock(raster, left, top, samples);
        if (raster.Sampling.Color == JpegColor.LumaChromaBlack)
        {
            JpegEncoderInk.ReadBlock(raster, left, top, samples[BlackOffset..]);
        }
    }

    /// <summary>Writes the luminance grid, two reduced chroma blocks and any full-resolution black grid.</summary>
    /// <typeparam name="TSink">The consumer of the scan symbols.</typeparam>
    /// <param name="sink">The operation on each Huffman symbol.</param>
    /// <param name="raster">The source pixels and frame geometry.</param>
    /// <param name="buffers">The scratch blocks and retained average predictors.</param>
    /// <param name="left">The first column of the unit.</param>
    /// <param name="top">The first row of the unit.</param>
    private static void WriteSubsampledUnit<TSink>(scoped ref TSink sink, scoped JpegEncoderRaster raster, scoped JpegEncoderScanBuffers buffers, int left, int top)
        where TSink : struct, IJpegEncoderBlockSink, allows ref struct
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        const int ChromaRedComponent = JpegEncoderSampling.ColourComponents - 1;
        var vertical = raster.Sampling.Vertical;
        var luma = buffers.Samples[..Block];
        var chromaBlue = buffers.Samples.Slice(Block, Block);
        var chromaRed = buffers.Samples.Slice(ChromaRedComponent * Block, Block);
        var blueChroma = buffers.Chroma[..Block];
        var redChroma = buffers.Chroma[Block..];
        for (var row = 0; row < vertical; row++)
        {
            for (var column = 0; column < raster.Sampling.Horizontal; column++)
            {
                var tileOffset = (row * Block / vertical) + (column * Side / JpegEncoderSampling.HalfChroma);
                JpegEncoderColours.ReadBlock(raster, left + (column * Side), top + (row * Side), buffers.Samples);
                WriteBlock(ref sink, buffers, luma, 0, 0);
                JpegEncoderChroma.ReduceTile(chromaBlue, blueChroma[tileOffset..], vertical);
                JpegEncoderChroma.ReduceTile(chromaRed, redChroma[tileOffset..], vertical);
            }
        }

        WriteBlock(ref sink, buffers, blueChroma, 1, 1);
        WriteBlock(ref sink, buffers, redChroma, ChromaRedComponent, 1);
        if (raster.Sampling.Color == JpegColor.LumaChromaBlack)
        {
            WriteBlackGrid(ref sink, raster, buffers, left, top);
        }
    }

    /// <summary>Writes full-resolution black blocks in minimum coded unit raster order after Cb and Cr (T.81 A.2.3).</summary>
    /// <typeparam name="TSink">The consumer of the scan symbols.</typeparam>
    /// <param name="sink">The operation on each Huffman symbol.</param>
    /// <param name="raster">The CMYK input and frame sampling.</param>
    /// <param name="buffers">The shared transform scratch and component predictors.</param>
    /// <param name="left">The first column of the unit.</param>
    /// <param name="top">The first row of the unit.</param>
    private static void WriteBlackGrid<TSink>(scoped ref TSink sink, scoped JpegEncoderRaster raster, scoped JpegEncoderScanBuffers buffers, int left, int top)
        where TSink : struct, IJpegEncoderBlockSink, allows ref struct
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        var black = buffers.Samples[..JpegDiscreteCosineTransformOrder.Coefficients];
        for (var row = 0; row < raster.Sampling.Vertical; row++)
        {
            for (var column = 0; column < raster.Sampling.Horizontal; column++)
            {
                JpegEncoderInk.ReadBlock(raster, left + (column * Side), top + (row * Side), black);
                WriteBlock(ref sink, buffers, black, JpegEncoderSampling.BlackComponent, 0);
            }
        }
    }

    /// <summary>Transforms and writes a single block using the component's own average history.</summary>
    /// <typeparam name="TSink">The consumer of the scan symbols.</typeparam>
    /// <param name="sink">The operation on each Huffman symbol.</param>
    /// <param name="buffers">The quantisation factors, coefficient scratch and predictors.</param>
    /// <param name="samples">The level-shifted component block.</param>
    /// <param name="component">The component index in the scan.</param>
    /// <param name="pair">The quantisation and Huffman table pair.</param>
    private static void WriteBlock<TSink>(scoped ref TSink sink, scoped JpegEncoderScanBuffers buffers, scoped ReadOnlySpan<float> samples, int component, int pair)
        where TSink : struct, IJpegEncoderBlockSink, allows ref struct
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        JpegForwardDiscreteCosineTransform.Transform(samples, buffers.Factors.Slice(pair * Block, Block), buffers.Coefficients);
        sink.WriteBlock(buffers.Coefficients, pair, ref buffers.Predictors[component]);
    }
}
