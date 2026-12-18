// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes eight-bit Huffman progressive JPEG (T.81 Annex G).</summary>
internal static class JpegProgressiveEncoder
{
    /// <summary>The stack budget for a small frame's 16-bit coefficients.</summary>
    private const int StackCoefficients = 8_192;

    /// <summary>Stores quantised blocks once, then emits the initial average and the detail band scans.</summary>
    /// <param name="raster">The packed input and frame sampling.</param>
    /// <param name="steps">The quantisation tables written to DQT.</param>
    /// <param name="factors">The reciprocal quantisation steps for the forward transform.</param>
    /// <param name="options">The restart and Huffman table options.</param>
    /// <param name="destination">The JPEG output writer.</param>
    /// <param name="cancellationToken">Cancels buffering and writing.</param>
    internal static void Write(
        JpegEncoderRaster raster,
        ReadOnlySpan<byte> steps,
        ReadOnlySpan<float> factors,
        JpegEncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var layout = JpegProgressiveLayout.Create(raster.Size, raster.Sampling);
        if (layout.PageCount == 1)
        {
            WriteSingle(raster, steps, factors, options, destination, layout, cancellationToken);
            return;
        }

        WritePaged(raster, steps, factors, options, destination, layout, cancellationToken);
    }

    /// <summary>Encodes small frames on the stack and other single-page frames with one rented array.</summary>
    /// <param name="raster">The packed input and frame sampling.</param>
    /// <param name="steps">The quantisation tables written to DQT.</param>
    /// <param name="factors">The reciprocal quantisation steps for the forward transform.</param>
    /// <param name="options">The restart and Huffman table options.</param>
    /// <param name="destination">The JPEG output writer.</param>
    /// <param name="layout">The interleaved coefficient layout.</param>
    /// <param name="cancellationToken">Cancels buffering and writing.</param>
    private static void WriteSingle(
        JpegEncoderRaster raster,
        ReadOnlySpan<byte> steps,
        ReadOnlySpan<float> factors,
        JpegEncodingOptions options,
        IBufferWriter<byte> destination,
        JpegProgressiveLayout layout,
        CancellationToken cancellationToken)
    {
        var count = layout.PageSamples(0);
        short[]? rented = null;
        Span<short> storage = count <= StackCoefficients ? stackalloc short[count] : (rented = ArrayPool<short>.Shared.Rent(count)).AsSpan(0, count);
        try
        {
            WriteFrame(raster, new(storage, [], layout), steps, factors, options, destination, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<short>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Rents separate pages so very large frames never depend on one image-sized array.</summary>
    /// <param name="raster">The packed input and frame sampling.</param>
    /// <param name="steps">The quantisation tables written to DQT.</param>
    /// <param name="factors">The reciprocal quantisation steps for the forward transform.</param>
    /// <param name="options">The restart and Huffman table options.</param>
    /// <param name="destination">The JPEG output writer.</param>
    /// <param name="layout">The interleaved coefficient layout.</param>
    /// <param name="cancellationToken">Cancels buffering and writing.</param>
    private static void WritePaged(
        JpegEncoderRaster raster,
        ReadOnlySpan<byte> steps,
        ReadOnlySpan<float> factors,
        JpegEncodingOptions options,
        IBufferWriter<byte> destination,
        JpegProgressiveLayout layout,
        CancellationToken cancellationToken)
    {
        var pages = ArrayPool<short[]>.Shared.Rent(layout.PageCount);
        var rented = 0;
        try
        {
            for (; rented < layout.PageCount; rented++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                pages[rented] = ArrayPool<short>.Shared.Rent(layout.PageSamples(rented));
            }

            WriteFrame(raster, new([], pages.AsSpan(0, rented), layout), steps, factors, options, destination, cancellationToken);
        }
        finally
        {
            for (var page = 0; page < rented; page++)
            {
                ArrayPool<short>.Shared.Return(pages[page]);
            }

            ArrayPool<short[]>.Shared.Return(pages, clearArray: true);
        }
    }

    /// <summary>Builds any image-specific tables and writes the frame and scans.</summary>
    /// <param name="raster">The frame sampling and dimensions.</param>
    /// <param name="source">The frame's quantised coefficients.</param>
    /// <param name="steps">The quantisation table entries.</param>
    /// <param name="factors">The reciprocal quantisation steps for the forward transform.</param>
    /// <param name="options">The entropy options for every scan.</param>
    /// <param name="destination">The JPEG output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void WriteFrame(
        JpegEncoderRaster raster,
        JpegProgressiveBuffer source,
        ReadOnlySpan<byte> steps,
        ReadOnlySpan<float> factors,
        JpegEncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var sink = new JpegProgressiveBufferSink(source);
        JpegEncoderScan.Visit(ref sink, raster, factors, 0, cancellationToken);
        Span<JpegProgressiveComponent> components = stackalloc JpegProgressiveComponent[JpegEncoderSampling.InkComponents];
        var selected = components[..raster.Sampling.Components];
        var offset = 0;
        for (var index = 0; index < selected.Length; index++)
        {
            var component = JpegProgressiveLayout.Component(raster.Size, raster.Sampling, index, offset);
            selected[index] = component;
            offset += component.UnitSamples;
        }

        Span<byte> definitions = stackalloc byte[JpegHuffmanOptimizer.MaximumDefinitionBytes];
        Span<uint> codes = stackalloc uint[JpegEncoderTables.HuffmanEntries];
        var length = options.OptimizeHuffman ? Count(source, selected, raster.Sampling.TablePairs, options, definitions, codes, cancellationToken) : 0;
        var activeCodes = options.OptimizeHuffman ? codes : JpegEncoderTables.HuffmanCodes;
        cancellationToken.ThrowIfCancellationRequested();
        JpegEncoderMarkers.WriteHeader(raster.Size, raster.Sampling, steps, definitions[..length], (ushort)options.RestartInterval, JpegMarker.StartOfFrame2, destination);
        WriteScans(source, selected, raster.Sampling, options, activeCodes, destination, cancellationToken);
        JpegEncoderMarkers.WriteEnd(destination);
    }

    /// <summary>Counts average, detail and end-of-band run symbols for all scans.</summary>
    /// <param name="source">The interleaved coefficient buffer.</param>
    /// <param name="components">The frame's component layouts.</param>
    /// <param name="pairs">The number of average and detail table pairs in use.</param>
    /// <param name="options">The restart interval and progression of the frame.</param>
    /// <param name="definitions">Receives the marker's Huffman table definitions.</param>
    /// <param name="codes">Receives the canonical encodings.</param>
    /// <param name="cancellationToken">Cancels scan traversal.</param>
    /// <returns>The number of definition bytes written.</returns>
    private static int Count(
        JpegProgressiveBuffer source,
        ReadOnlySpan<JpegProgressiveComponent> components,
        int pairs,
        JpegEncodingOptions options,
        Span<byte> definitions,
        Span<uint> codes,
        CancellationToken cancellationToken)
    {
        Span<uint> frequencies = stackalloc uint[JpegEncoderTables.HuffmanEntries];
        frequencies.Clear();
        var sink = new JpegHuffmanFrequencySink(frequencies);
        var bits = options.SuccessiveApproximationBits;
        JpegProgressiveAverage.Scan(ref sink, source, components, JpegSuccessiveApproximation.AtPass(bits, 0), options.RestartInterval, cancellationToken);
        for (var pass = 0; pass <= bits; pass++)
        {
            var approximation = JpegSuccessiveApproximation.AtPass(bits, pass);
            var low = new JpegProgressiveDetailSettings(
                JpegEncoderBand.LowDetail with { Approximation = approximation },
                options.RestartInterval,
                JpegProgressiveDetail.LongestRun);
            var high = low with { Band = JpegEncoderBand.HighDetail with { Approximation = approximation } };
            foreach (var component in components)
            {
                JpegProgressiveDetail.Scan(ref sink, source, component, low, cancellationToken);
                JpegProgressiveDetail.Scan(ref sink, source, component, high, cancellationToken);
            }
        }

        return JpegHuffmanOptimizer.Build(frequencies, pairs, definitions, codes);
    }

    /// <summary>Emits the initial scans and any successive refinement passes.</summary>
    /// <param name="source">The interleaved coefficient buffer.</param>
    /// <param name="components">The frame's component layouts.</param>
    /// <param name="sampling">The JPEG frame's sampling and component identifiers.</param>
    /// <param name="options">The restart interval and table selection.</param>
    /// <param name="codes">The active canonical Huffman codes.</param>
    /// <param name="destination">The destination for SOS markers and entropy bytes.</param>
    /// <param name="cancellationToken">Cancels scan traversal.</param>
    private static void WriteScans(
        JpegProgressiveBuffer source,
        ReadOnlySpan<JpegProgressiveComponent> components,
        JpegEncoderSampling sampling,
        JpegEncodingOptions options,
        ReadOnlySpan<uint> codes,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        Span<byte> entropy = stackalloc byte[JpegEncoderScan.EntropyBufferBytes];
        var output = new JpegProgressiveOutput(destination, sampling, entropy, codes);
        var bits = options.SuccessiveApproximationBits;
        for (var pass = 0; pass <= bits; pass++)
        {
            WritePass(source, components, options, output, JpegSuccessiveApproximation.AtPass(bits, pass), cancellationToken);
        }
    }

    /// <summary>Emits the average, low-AC and high-AC scans at one approximation position.</summary>
    /// <param name="source">The interleaved coefficient buffer.</param>
    /// <param name="components">The frame's component layouts.</param>
    /// <param name="options">The table and restart settings.</param>
    /// <param name="output">The writer for the current frame.</param>
    /// <param name="approximation">The truncation or refinement being sent.</param>
    /// <param name="cancellationToken">Cancels scan traversal.</param>
    private static void WritePass(
        JpegProgressiveBuffer source,
        ReadOnlySpan<JpegProgressiveComponent> components,
        JpegEncodingOptions options,
        JpegProgressiveOutput output,
        JpegSuccessiveApproximation approximation,
        CancellationToken cancellationToken)
    {
        var constantCoefficientBand = default(JpegEncoderBand) with { Approximation = approximation };
        var sink = output.Begin(constantCoefficientBand, 0, components.Length);
        JpegProgressiveAverage.Scan(ref sink, source, components, approximation, options.RestartInterval, cancellationToken);
        sink.Finish();
        var maximumRun = options.OptimizeHuffman ? JpegProgressiveDetail.LongestRun : 1;
        var lowBand = JpegEncoderBand.LowDetail with { Approximation = approximation };
        var highBand = JpegEncoderBand.HighDetail with { Approximation = approximation };
        WriteDetailBand(source, components, new(lowBand, options.RestartInterval, maximumRun), output, cancellationToken);
        WriteDetailBand(source, components, new(highBand, options.RestartInterval, maximumRun), output, cancellationToken);
    }

    /// <summary>Emits the non-interleaved scans for one spectral band.</summary>
    /// <param name="source">The interleaved coefficient buffer.</param>
    /// <param name="components">The frame's component layouts.</param>
    /// <param name="settings">The detail band and coding limits.</param>
    /// <param name="output">The writer for these scans.</param>
    /// <param name="cancellationToken">Cancels scan traversal.</param>
    private static void WriteDetailBand(
        JpegProgressiveBuffer source,
        ReadOnlySpan<JpegProgressiveComponent> components,
        JpegProgressiveDetailSettings settings,
        JpegProgressiveOutput output,
        CancellationToken cancellationToken)
    {
        for (var index = 0; index < components.Length; index++)
        {
            var sink = output.Begin(settings.Band, index, 1);
            JpegProgressiveDetail.Scan(ref sink, source, components[index], settings, cancellationToken);
            sink.Finish();
        }
    }
}
