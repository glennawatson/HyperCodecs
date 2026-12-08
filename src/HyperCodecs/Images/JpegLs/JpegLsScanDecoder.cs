// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Decodes a JPEG-LS scan one minimum coded unit at a time.</summary>
internal static class JpegLsScanDecoder
{
    /// <summary>The number of row buffers needed for prediction.</summary>
    private const int RowBuffers = 2;

    /// <summary>The number of distinct restart marker codes.</summary>
    private const int RestartCycle = 8;

    /// <summary>Gets the length of the prediction row buffer for a scan.</summary>
    /// <param name="stride">The samples in one row of one component, including the borders.</param>
    /// <param name="channels">The number of components in the scan.</param>
    /// <returns>The number of samples that the buffer holds.</returns>
    /// <exception cref="InvalidDataException">The prediction rows do not fit in a single buffer.</exception>
    internal static int GetBufferLength(int stride, int channels)
    {
        if (stride > Array.MaxLength / channels / RowBuffers)
        {
            throw new InvalidDataException("The JPEG-LS prediction rows exceed the buffer size limit.");
        }

        return stride * channels * RowBuffers;
    }

    /// <summary>Writes the components in this scan and leaves the reader at the next marker.</summary>
    /// <param name="entropy">The reader at the first entropy byte.</param>
    /// <param name="destination">The packed frame output.</param>
    /// <param name="scan">The component layout and scan parameters.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    /// <exception cref="InvalidDataException">The prediction rows do not fit in a single buffer.</exception>
    internal static void Decode(scoped ref JpegLsEntropy entropy, Span<byte> destination, in JpegLsScan scan, CancellationToken cancellationToken)
    {
        var stride = scan.Size.Width + JpegLsRows.BorderSamples;
        var bufferLength = GetBufferLength(stride, scan.Channels.Count);
        var buffer = ArrayPool<ushort>.Shared.Rent(bufferLength);
        try
        {
            var rows = new JpegLsRows(buffer.AsSpan(0, bufferLength), stride);
            ReadRows(ref entropy, destination, in rows, scan, cancellationToken);
        }
        finally
        {
            ArrayPool<ushort>.Shared.Return(buffer);
        }
    }

    /// <summary>Decodes row groups with independent prediction and coding at each restart.</summary>
    /// <param name="entropy">The entropy reader.</param>
    /// <param name="destination">The packed frame output.</param>
    /// <param name="initialRows">The prediction row buffers.</param>
    /// <param name="scan">The scan parameters.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    private static void ReadRows(
        scoped ref JpegLsEntropy entropy,
        Span<byte> destination,
        scoped in JpegLsRows initialRows,
        in JpegLsScan scan,
        CancellationToken cancellationToken)
    {
        Span<JpegLsContext> contexts = stackalloc JpegLsContext[JpegLsPrediction.ContextCount];
        Span<int> runIndices = stackalloc int[JpegLsFrame.RedGreenBlueComponents];
        var rows = initialRows;
        var height = scan.Size.Height;
        var interval = scan.RestartInterval == 0 ? height : (int)Math.Min((uint)height, scan.RestartInterval);
        var row = 0;
        var restart = 0;
        var stride = rows.Width * ImageSize.PixelBytes;
        while (row < height)
        {
            rows.Reset();
            runIndices.Clear();
            JpegLsPrediction.Initialize(contexts, scan.Parameters.Range);
            var end = Math.Min(row + (long)interval, height);
            for (; row < end; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadRow(ref entropy, in rows, contexts, runIndices, scan);
                JpegLsOutput.WriteRow(destination.Slice(row * stride, stride), in rows, scan);
                rows = rows.Advance();
            }

            if (row >= height)
            {
                break;
            }

            entropy.Restart(JpegLsMarkers.FirstRestart + restart);
            restart = (restart + 1) % RestartCycle;
        }
    }

    /// <summary>Reads one row of every component of the scan.</summary>
    /// <param name="entropy">The entropy reader.</param>
    /// <param name="rows">The prediction row buffers.</param>
    /// <param name="contexts">The shared JPEG-LS contexts.</param>
    /// <param name="runIndices">The run indexes, one per component unless sample-interleaved.</param>
    /// <param name="scan">The scan parameters.</param>
    private static void ReadRow(
        scoped ref JpegLsEntropy entropy,
        scoped in JpegLsRows rows,
        scoped Span<JpegLsContext> contexts,
        scoped Span<int> runIndices,
        in JpegLsScan scan)
    {
        if (scan.Interleave == JpegLsInterleave.Sample)
        {
            ReadSampleRow(ref entropy, in rows, contexts, ref runIndices[0], scan.Parameters);
            return;
        }

        for (var component = 0; component < scan.Channels.Count; component++)
        {
            ReadComponentRow(ref entropy, rows.Previous(component), rows.Current(component), contexts, ref runIndices[component], scan.Parameters);
        }
    }

    /// <summary>Decodes a row in which each sample has its own run decision.</summary>
    /// <param name="entropy">The entropy reader.</param>
    /// <param name="previous">The previous row of this component.</param>
    /// <param name="current">The current row of this component.</param>
    /// <param name="contexts">The shared JPEG-LS contexts.</param>
    /// <param name="runIndex">This component's cumulative run index.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void ReadComponentRow(
        scoped ref JpegLsEntropy entropy,
        scoped ReadOnlySpan<ushort> previous,
        scoped Span<ushort> current,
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
                current[column] = ReadRegular(ref entropy, contexts, previous, current, column, context, parameters);
                column++;
                continue;
            }

            var length = ReadRun(ref entropy, end - column, ref runIndex);
            var left = current[column - 1];
            current.Slice(column, length).Fill(left);
            column += length;
            if (column == end)
            {
                break;
            }

            var above = previous[column];
            var type = Math.Abs(left - above) <= parameters.Near ? 1 : 0;
            current[column] = JpegLsPrediction.ReadRunInterruption(
                ref entropy,
                contexts,
                new(left, above),
                type,
                parameters.Limit - JpegLsRun.Exponents[runIndex] - 1,
                parameters);
            runIndex = Math.Max(0, runIndex - 1);
            column++;
        }
    }

    /// <summary>Decodes a row in which the components of a pixel share a run decision.</summary>
    /// <param name="entropy">The entropy reader.</param>
    /// <param name="rows">The prediction row buffers.</param>
    /// <param name="contexts">The shared JPEG-LS contexts.</param>
    /// <param name="runIndex">The run index shared by the components.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void ReadSampleRow(
        scoped ref JpegLsEntropy entropy,
        scoped in JpegLsRows rows,
        scoped Span<JpegLsContext> contexts,
        scoped ref int runIndex,
        in JpegLsParameters parameters)
    {
        Span<int> contextIndices = stackalloc int[JpegLsFrame.RedGreenBlueComponents];
        var count = rows.Count;
        contextIndices = contextIndices[..count];
        var column = 1;
        while (column <= rows.Width)
        {
            for (var component = 0; component < count; component++)
            {
                contextIndices[component] = JpegLsPrediction.GetContext(rows.Previous(component), rows.Current(component), column, parameters);
            }

            if (contextIndices.ContainsAnyExcept(0))
            {
                ReadRegularSamples(ref entropy, in rows, contexts, contextIndices, column, parameters);
                column++;
                continue;
            }

            var length = ReadRun(ref entropy, rows.Width + 1 - column, ref runIndex);
            FillRun(in rows, column, length);
            column += length;
            if (column > rows.Width)
            {
                break;
            }

            ReadInterruptedSamples(ref entropy, in rows, contexts, column, runIndex, parameters);
            runIndex = Math.Max(0, runIndex - 1);
            column++;
        }
    }

    /// <summary>Reads the run length without consuming a residual when the run reaches the row end.</summary>
    /// <param name="entropy">The entropy reader.</param>
    /// <param name="remaining">The number of samples left in this row.</param>
    /// <param name="runIndex">The index into the adaptive run code lengths.</param>
    /// <returns>The decoded run length.</returns>
    /// <exception cref="InvalidDataException">A truncated run would exceed the remaining row.</exception>
    private static int ReadRun(scoped ref JpegLsEntropy entropy, int remaining, scoped ref int runIndex)
    {
        var count = 0;
        var exponents = JpegLsRun.Exponents;
        while (entropy.ReadBit() != 0)
        {
            var block = 1 << exponents[runIndex];
            if (block > remaining - count)
            {
                return remaining;
            }

            count += block;
            runIndex = Math.Min(exponents.Length - 1, runIndex + 1);
            if (count == remaining)
            {
                return count;
            }
        }

        count += entropy.ReadBits(exponents[runIndex]);
        return count < remaining
            ? count
            : throw new InvalidDataException("A JPEG-LS run extends beyond the current row.");
    }

    /// <summary>Initializes each component in a run with its own left neighbour.</summary>
    /// <param name="rows">The current prediction rows.</param>
    /// <param name="column">The initial column of the run.</param>
    /// <param name="length">The number of repeated columns.</param>
    private static void FillRun(scoped in JpegLsRows rows, int column, int length)
    {
        for (var component = 0; component < rows.Count; component++)
        {
            var current = rows.Current(component);
            current.Slice(column, length).Fill(current[column - 1]);
        }
    }

    /// <summary>Reads the regular-mode symbols of one sample-interleaved pixel.</summary>
    /// <param name="entropy">The entropy reader.</param>
    /// <param name="rows">The prediction row buffers.</param>
    /// <param name="contexts">The shared JPEG-LS contexts.</param>
    /// <param name="contextIndices">The signed context indexes for this pixel.</param>
    /// <param name="column">The column within each padded row.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void ReadRegularSamples(
        scoped ref JpegLsEntropy entropy,
        scoped in JpegLsRows rows,
        scoped Span<JpegLsContext> contexts,
        scoped ReadOnlySpan<int> contextIndices,
        int column,
        in JpegLsParameters parameters)
    {
        for (var component = 0; component < contextIndices.Length; component++)
        {
            var current = rows.Current(component);
            current[column] = ReadRegular(ref entropy, contexts, rows.Previous(component), current, column, contextIndices[component], parameters);
        }
    }

    /// <summary>Reads the interruption symbols of one sample-interleaved pixel.</summary>
    /// <param name="entropy">The entropy reader.</param>
    /// <param name="rows">The prediction row buffers.</param>
    /// <param name="contexts">The shared JPEG-LS contexts.</param>
    /// <param name="column">The column within each padded row.</param>
    /// <param name="runIndex">The run index before its interruption adjustment.</param>
    /// <param name="parameters">The coding parameters.</param>
    private static void ReadInterruptedSamples(
        scoped ref JpegLsEntropy entropy,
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
            current[column] = JpegLsPrediction.ReadRunInterruption(ref entropy, contexts, neighbors, 0, limit, parameters);
        }
    }

    /// <summary>Reads one regular-mode symbol using its signed context.</summary>
    /// <param name="entropy">The entropy reader.</param>
    /// <param name="contexts">The shared JPEG-LS contexts.</param>
    /// <param name="previous">The prior prediction row.</param>
    /// <param name="current">The current prediction row.</param>
    /// <param name="column">The column within the padded rows.</param>
    /// <param name="context">The signed context index.</param>
    /// <param name="parameters">The coding parameters.</param>
    /// <returns>The reconstructed sample.</returns>
    private static ushort ReadRegular(
        scoped ref JpegLsEntropy entropy,
        scoped Span<JpegLsContext> contexts,
        scoped ReadOnlySpan<ushort> previous,
        scoped ReadOnlySpan<ushort> current,
        int column,
        int context,
        in JpegLsParameters parameters)
    {
        var sign = context < 0 ? -1 : 1;
        var prediction = JpegLsPrediction.Predictor(current[column - 1], previous[column], previous[column - 1]);
        return JpegLsPrediction.ReadRegular(ref entropy, ref contexts[Math.Abs(context)], sign, prediction, parameters);
    }
}
