// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Reconstructs every sample of a lossless scan in minimum coded unit order.</summary>
/// <param name="samples">The working sample planes.</param>
/// <param name="tables">The selected scan's Huffman tables.</param>
/// <param name="prediction">The scan's reconstruction parameters.</param>
internal readonly ref struct JpegLosslessEntropy(
    Span<ushort> samples,
    in JpegHuffmanTables tables,
    JpegLosslessScan prediction)
{
    /// <summary>The mask that wraps restart marker indexes after RST7.</summary>
    private const int RestartMask = 7;

    /// <summary>The working sample planes.</summary>
    private readonly Span<ushort> _samples = samples;

    /// <summary>The active Huffman table storage.</summary>
    private readonly JpegHuffmanTables _tables = tables;

    /// <summary>Reconstructs the sample units in the current scan.</summary>
    /// <param name="source">The source after the scan header.</param>
    /// <param name="components">The component planes in frame order.</param>
    /// <param name="selectors">The components in scan order with their average table selectors.</param>
    /// <param name="interleavedUnits">The minimum coded unit grid for interleaved scans.</param>
    /// <param name="restartInterval">The number of units between restart markers, or zero when disabled.</param>
    /// <param name="cancellationToken">Cancels sample reconstruction.</param>
    /// <returns>The number of bytes read before the next marker.</returns>
    /// <exception cref="InvalidDataException">The restart interval does not align with the scan's coded unit rows.</exception>
    internal int Read(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<JpegComponent> components,
        ReadOnlySpan<JpegLosslessSelector> selectors,
        ImageSize interleavedUnits,
        int restartInterval,
        CancellationToken cancellationToken)
    {
        var interleaved = selectors.Length > 1;
        var units = interleaved ? interleavedUnits : components[selectors[0].Component].Size;
        if (restartInterval % units.Width != 0)
        {
            throw new InvalidDataException("A lossless JPEG restart interval must end at a row boundary.");
        }

        var bits = new JpegEntropyBits(source);
        var restartRows = restartInterval / units.Width;
        var restart = 0;
        var nextRestart = restartRows;
        for (var row = 0; row < units.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var firstRow = row == 0;
            if (row != 0 && row == nextRestart)
            {
                bits.Restart(restart);
                restart = (restart + 1) & RestartMask;
                nextRestart += restartRows;
                firstRow = true;
            }

            ReadRow(ref bits, components, selectors, new(0, row, units.Width, interleaved, firstRow));
        }

        bits.Finish();
        return bits.Consumed;
    }

    /// <summary>Reads a row of minimum coded units.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="components">The frame component layouts.</param>
    /// <param name="selectors">The components and entropy tables in scan order.</param>
    /// <param name="position">The position and layout of the current minimum coded unit row.</param>
    private void ReadRow(
        scoped ref JpegEntropyBits bits,
        ReadOnlySpan<JpegComponent> components,
        ReadOnlySpan<JpegLosslessSelector> selectors,
        JpegLosslessUnit position)
    {
        for (var column = 0; column < position.Columns; column++)
        {
            foreach (var (component, table) in selectors)
            {
                ReadUnit(ref bits, components[component], table, position with { Column = column });
            }
        }
    }

    /// <summary>Reads the samples of one component within a minimum coded unit.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="component">The destination plane.</param>
    /// <param name="table">The average table selector.</param>
    /// <param name="position">The minimum coded unit position and layout.</param>
    private void ReadUnit(scoped ref JpegEntropyBits bits, in JpegComponent component, int table, JpegLosslessUnit position)
    {
        var width = position.Interleaved ? component.Sampling.Width : 1;
        var height = position.Interleaved ? component.Sampling.Height : 1;
        var plane = _samples[component.Offset..];
        var left = position.Column * width;
        var top = position.Row * height;
        for (var row = 0; row < height; row++)
        {
            var rowOffset = ((top + row) * component.Stride) + left;
            for (var column = 0; column < width; column++)
            {
                var index = rowOffset + column;
                var predictor = prediction.Predict(plane, index, component.Stride, left + column == 0, position.FirstRow && row == 0);
                var category = _tables.ReadSymbol(ref bits, table);
                var difference = JpegHuffman.ReadDifference(ref bits, category);
                plane[index] = unchecked((ushort)(predictor + difference));
            }
        }
    }
}
