// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Feeds reconstructed lossless rows to the JPEG-LS scan coding procedures.</summary>
internal static class JpegLsScanEncoder
{
    /// <summary>The adjacent row buffers needed for prediction.</summary>
    private const int RowBuffers = 2;

    /// <summary>The maximum number of entropy bytes in one write.</summary>
    private const int EntropyBlockBytes = 4_096;

    /// <summary>Writes a complete lossless scan, including its segment header.</summary>
    /// <param name="pixels">The validated packed input pixels.</param>
    /// <param name="destination">The writer positioned at the start of the scan.</param>
    /// <param name="layout">The dimensions, components and interleave of this scan.</param>
    /// <param name="cancellationToken">Cancels row output.</param>
    internal static void Write(
        ReadOnlySpan<byte> pixels,
        IBufferWriter<byte> destination,
        JpegLsScanLayout layout,
        CancellationToken cancellationToken)
    {
        var stride = layout.Size.Width + JpegLsRows.BorderSamples;
        var bufferLength = stride * layout.Components * RowBuffers;
        var rented = ArrayPool<ushort>.Shared.Rent(bufferLength);
        try
        {
            JpegLsEncoderMarkers.WriteScan(destination, layout.FirstComponent, layout.Components, layout.Interleave);
            Span<byte> scratch = stackalloc byte[EntropyBlockBytes];
            var entropy = new JpegLsEntropyWriter(destination, scratch);
            var rows = new JpegLsRows(rented.AsSpan(0, bufferLength), stride);
            WriteRows(ref entropy, pixels, in rows, layout, cancellationToken);
            entropy.Finish();
        }
        finally
        {
            ArrayPool<ushort>.Shared.Return(rented);
        }
    }

    /// <summary>Writes the scan in the input image's row order.</summary>
    /// <param name="entropy">The writer immediately after the scan header.</param>
    /// <param name="pixels">The exact packed input pixels.</param>
    /// <param name="initialRows">The pooled prediction storage.</param>
    /// <param name="layout">The selected components and scan order.</param>
    /// <param name="cancellationToken">Cancels encoding between rows.</param>
    private static void WriteRows(
        scoped ref JpegLsEntropyWriter entropy,
        scoped ReadOnlySpan<byte> pixels,
        scoped in JpegLsRows initialRows,
        JpegLsScanLayout layout,
        CancellationToken cancellationToken)
    {
        var parameters = JpegLsParameters.Create(JpegLsEncoderMarkers.Precision, 0, default);
        Span<JpegLsContext> contexts = stackalloc JpegLsContext[JpegLsPrediction.ContextCount];
        Span<int> runs = stackalloc int[JpegLsFrame.RedGreenBlueComponents];
        runs.Clear();
        JpegLsPrediction.Initialize(contexts, parameters.Range);
        var rows = initialRows;
        rows.Reset();
        var rowBytes = layout.Size.Width * ImageSize.PixelBytes;
        for (var offset = 0; offset < pixels.Length; offset += rowBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LoadRow(pixels.Slice(offset, rowBytes), in rows, layout.FirstComponent);
            WriteRow(ref entropy, in rows, contexts, runs, layout.Interleave, parameters);
            rows = rows.Advance();
        }
    }

    /// <summary>Loads ordinary samples without changing the causal virtual edge samples.</summary>
    /// <param name="pixels">The packed row.</param>
    /// <param name="rows">The prediction row views.</param>
    /// <param name="firstComponent">The first packed channel index.</param>
    private static void LoadRow(scoped ReadOnlySpan<byte> pixels, scoped in JpegLsRows rows, int firstComponent)
    {
        for (var component = 0; component < rows.Count; component++)
        {
            JpegLsInput.CopyComponent(pixels, rows.Current(component)[1..^1], firstComponent + component);
        }
    }

    /// <summary>Writes a minimum coded unit in its interleave order.</summary>
    /// <param name="entropy">The current scan writer.</param>
    /// <param name="rows">The current and previous sample rows.</param>
    /// <param name="contexts">The statistics shared across the scan.</param>
    /// <param name="runs">The run indexes, shared or component-specific.</param>
    /// <param name="interleave">The scan's component order.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void WriteRow(
        scoped ref JpegLsEntropyWriter entropy,
        scoped in JpegLsRows rows,
        scoped Span<JpegLsContext> contexts,
        scoped Span<int> runs,
        JpegLsInterleave interleave,
        in JpegLsParameters parameters)
    {
        if (interleave == JpegLsInterleave.Sample)
        {
            WriteSampleRow(ref entropy, in rows, contexts, ref runs[0], parameters);
            return;
        }

        for (var component = 0; component < rows.Count; component++)
        {
            WriteComponentRow(ref entropy, rows.Previous(component), rows.Current(component), contexts, ref runs[component], parameters);
        }
    }

    /// <summary>Writes one component using its own run index.</summary>
    /// <param name="entropy">The current scan writer.</param>
    /// <param name="previous">The preceding sample row.</param>
    /// <param name="current">The sample row to encode.</param>
    /// <param name="contexts">The statistics shared across the scan.</param>
    /// <param name="runIndex">The run index of this component.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void WriteComponentRow(
        scoped ref JpegLsEntropyWriter entropy,
        scoped ReadOnlySpan<ushort> previous,
        scoped ReadOnlySpan<ushort> current,
        scoped Span<JpegLsContext> contexts,
        scoped ref int runIndex,
        in JpegLsParameters parameters)
    {
        var end = current.Length - 1;
        var column = 1;
        while (column < end)
        {
            var context = JpegLsPrediction.GetContext(previous, current, column, parameters);
            if (context != 0)
            {
                JpegLsWritePrediction.WriteRegular(ref entropy, contexts, previous, current, column, context, parameters);
                column++;
                continue;
            }

            var left = current[column - 1];
            var runLength = FindRunLength(current[column..end], left);
            column += runLength;
            JpegLsRun.Write(ref entropy, runLength, column == end, ref runIndex);
            if (column == end)
            {
                break;
            }

            var above = previous[column];
            var type = left == above ? 1 : 0;
            var limit = parameters.Limit - JpegLsRun.Exponents[runIndex] - 1;
            JpegLsWritePrediction.WriteInterruption(ref entropy, contexts, new(left, above), current[column], type, limit, parameters);
            runIndex = Math.Max(0, runIndex - 1);
            column++;
        }
    }

    /// <summary>Writes pixels whose components use the same run decision.</summary>
    /// <param name="entropy">The current scan writer.</param>
    /// <param name="rows">The sample rows in component order.</param>
    /// <param name="contexts">The statistics shared across the scan.</param>
    /// <param name="runIndex">The run index shared by all components.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void WriteSampleRow(
        scoped ref JpegLsEntropyWriter entropy,
        scoped in JpegLsRows rows,
        scoped Span<JpegLsContext> contexts,
        scoped ref int runIndex,
        in JpegLsParameters parameters)
    {
        Span<int> indices = stackalloc int[JpegLsFrame.RedGreenBlueComponents];
        indices = indices[..rows.Count];
        var end = rows.Width + 1;
        var column = 1;
        while (column < end)
        {
            GetPixelContexts(in rows, indices, column, parameters);
            if (indices.ContainsAnyExcept(0))
            {
                WriteRegularPixel(ref entropy, in rows, indices, contexts, column, parameters);
                column++;
                continue;
            }

            var runLength = FindSampleRun(in rows, column, end - column);
            column += runLength;
            JpegLsRun.Write(ref entropy, runLength, column == end, ref runIndex);
            if (column == end)
            {
                break;
            }

            WriteInterruptedPixel(ref entropy, in rows, contexts, column, runIndex, parameters);
            runIndex = Math.Max(0, runIndex - 1);
            column++;
        }
    }

    /// <summary>Finds the number of consecutive samples equal to the given run value.</summary>
    /// <param name="samples">The remaining samples in a single component.</param>
    /// <param name="value">The value at the left edge of the run.</param>
    /// <returns>The length of the run inside the supplied samples.</returns>
    private static int FindRunLength(scoped ReadOnlySpan<ushort> samples, ushort value)
    {
        var firstDifferent = samples.IndexOfAnyExcept(value);
        return firstDifferent < 0 ? samples.Length : firstDifferent;
    }

    /// <summary>Finds consecutive pixels for which every component matches its run value.</summary>
    /// <param name="rows">The sample rows in component order.</param>
    /// <param name="column">The padded starting column.</param>
    /// <param name="remaining">The number of pixels remaining in the current row.</param>
    /// <returns>The run length common to all components.</returns>
    private static int FindSampleRun(scoped in JpegLsRows rows, int column, int remaining)
    {
        var length = remaining;
        for (var component = 0; component < rows.Count && length != 0; component++)
        {
            var current = rows.Current(component);
            length = FindRunLength(current.Slice(column, length), current[column - 1]);
        }

        return length;
    }

    /// <summary>Determines all the contexts needed for the joint run decision.</summary>
    /// <param name="rows">The current and previous sample rows.</param>
    /// <param name="indices">The signed context indexes to fill.</param>
    /// <param name="column">The padded column of this pixel.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void GetPixelContexts(
        scoped in JpegLsRows rows,
        scoped Span<int> indices,
        int column,
        in JpegLsParameters parameters)
    {
        for (var component = 0; component < indices.Length; component++)
        {
            indices[component] = JpegLsPrediction.GetContext(rows.Previous(component), rows.Current(component), column, parameters);
        }
    }

    /// <summary>Writes a regular sample for every component of the current pixel.</summary>
    /// <param name="entropy">The current scan writer.</param>
    /// <param name="rows">The current and previous sample rows.</param>
    /// <param name="indices">The signed context indexes for this pixel.</param>
    /// <param name="contexts">The statistics shared across the scan.</param>
    /// <param name="column">The padded column of this pixel.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void WriteRegularPixel(
        scoped ref JpegLsEntropyWriter entropy,
        scoped in JpegLsRows rows,
        scoped ReadOnlySpan<int> indices,
        scoped Span<JpegLsContext> contexts,
        int column,
        in JpegLsParameters parameters)
    {
        for (var component = 0; component < indices.Length; component++)
        {
            JpegLsWritePrediction.WriteRegular(
                ref entropy,
                contexts,
                rows.Previous(component),
                rows.Current(component),
                column,
                indices[component],
                parameters);
        }
    }

    /// <summary>Writes every component of a run interruption using RItype zero as required by T.87 B.3.</summary>
    /// <param name="entropy">The current scan writer.</param>
    /// <param name="rows">The sample rows.</param>
    /// <param name="contexts">The statistics shared across the scan.</param>
    /// <param name="column">The padded column of the interruption pixel.</param>
    /// <param name="runIndex">The index before the interruption decreases it.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void WriteInterruptedPixel(
        scoped ref JpegLsEntropyWriter entropy,
        scoped in JpegLsRows rows,
        scoped Span<JpegLsContext> contexts,
        int column,
        int runIndex,
        in JpegLsParameters parameters)
    {
        var limit = parameters.Limit - JpegLsRun.Exponents[runIndex] - 1;
        for (var component = 0; component < rows.Count; component++)
        {
            var current = rows.Current(component);
            var neighbors = new JpegLsNeighbors(current[column - 1], rows.Previous(component)[column]);
            JpegLsWritePrediction.WriteInterruption(ref entropy, contexts, neighbors, current[column], 0, limit, parameters);
        }
    }
}
