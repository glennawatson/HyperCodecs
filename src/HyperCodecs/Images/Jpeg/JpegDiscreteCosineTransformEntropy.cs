// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes one discrete cosine transform scan in minimum coded unit order.</summary>
/// <param name="coefficients">The padded frame coefficient planes.</param>
/// <param name="components">The component geometry in frame order.</param>
/// <param name="tables">The active Huffman tables.</param>
/// <param name="spectral">The coefficient band carried by this scan.</param>
/// <param name="progressive">Whether the scan belongs to a progressive frame.</param>
internal readonly ref struct JpegDiscreteCosineTransformEntropy(
    Span<int> coefficients,
    ReadOnlySpan<JpegComponent> components,
    in JpegHuffmanTables tables,
    JpegDiscreteCosineTransformSpectral spectral,
    bool progressive)
{
    /// <summary>The maximum component count in this decoder.</summary>
    private const int ComponentLimit = 4;

    /// <summary>The mask for the repeating RST0 through RST7 indexes.</summary>
    private const int RestartMask = 7;

    /// <summary>The padded coefficient planes.</summary>
    private readonly Span<int> _coefficients = coefficients;

    /// <summary>The component geometry in frame order.</summary>
    private readonly ReadOnlySpan<JpegComponent> _components = components;

    /// <summary>The active Huffman tables.</summary>
    private readonly JpegHuffmanTables _tables = tables;

    /// <summary>Reads a scan and leaves its terminating marker for the frame parser.</summary>
    /// <param name="source">The bytes after the scan header.</param>
    /// <param name="selectors">The component and table selectors in scan order.</param>
    /// <param name="interleavedUnits">The interleaved minimum coded unit grid.</param>
    /// <param name="restartInterval">The number of units between restart markers, or zero.</param>
    /// <param name="recoverTruncated">Whether to keep coefficients read before physical end.</param>
    /// <param name="unstuffed">Whether FF bytes are unescaped entropy data.</param>
    /// <param name="cancellationToken">Cancels scan decoding.</param>
    /// <returns>The number of bytes consumed.</returns>
    internal int Read(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<JpegDiscreteCosineTransformSelector> selectors,
        ImageSize interleavedUnits,
        int restartInterval,
        bool recoverTruncated,
        bool unstuffed,
        CancellationToken cancellationToken)
    {
        var bits = new JpegEntropyBits(source, recoverTruncated, unstuffed);
        ReadUnits(ref bits, selectors, interleavedUnits, restartInterval, cancellationToken);
        return bits.FailedAtEnd ? source.Length : bits.Consumed;
    }

    /// <summary>Checks that an end-of-band run does not cross a restart or scan boundary.</summary>
    /// <param name="emptyBlocks">The number of blocks remaining in the run.</param>
    /// <exception cref="InvalidDataException">The run has not ended at the entropy segment boundary.</exception>
    private static void CheckEndRun(int emptyBlocks)
    {
        if (emptyBlocks != 0)
        {
            throw new InvalidDataException("Progressive JPEG end run exceeds the entropy segment.");
        }
    }

    /// <summary>Reads the coded units and their restart markers before checking final padding.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="selectors">The scan's component and table selectors.</param>
    /// <param name="interleavedUnits">The minimum coded unit grid for interleaved scans.</param>
    /// <param name="restartInterval">The number of units per restart, or zero.</param>
    /// <param name="cancellationToken">Cancels scan decoding.</param>
    private void ReadUnits(
        scoped ref JpegEntropyBits bits,
        scoped ReadOnlySpan<JpegDiscreteCosineTransformSelector> selectors,
        ImageSize interleavedUnits,
        int restartInterval,
        CancellationToken cancellationToken)
    {
        Span<int> predictors = stackalloc int[ComponentLimit];
        predictors.Clear();
        var interleaved = selectors.Length > 1;
        var units = interleaved ? interleavedUnits : _components[selectors[0].Component].Size;
        var nextRestart = restartInterval;
        var restart = 0;
        var emptyBlocks = 0;
        var unit = 0;
        for (var row = 0; row < units.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < units.Width; column++)
            {
                if (unit != 0 && unit == nextRestart)
                {
                    CheckEndRun(emptyBlocks);
                    bits.Restart(restart);
                    if (bits.FailedAtEnd)
                    {
                        return;
                    }

                    predictors.Clear();
                    nextRestart += restartInterval;
                    restart = (restart + 1) & RestartMask;
                }

                ReadUnit(ref bits, selectors, predictors, new(column, row, interleaved), ref emptyBlocks);
                if (bits.FailedAtEnd)
                {
                    return;
                }

                unit++;
            }
        }

        CheckEndRun(emptyBlocks);
        bits.Finish();
    }

    /// <summary>Reads the blocks of every selected component in a coded unit.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="selectors">The component and table selectors in scan order.</param>
    /// <param name="predictors">The average predictor for each frame component.</param>
    /// <param name="unit">The coded unit position and layout.</param>
    /// <param name="emptyBlocks">The remaining blocks in a progressive end run.</param>
    private void ReadUnit(
        scoped ref JpegEntropyBits bits,
        scoped ReadOnlySpan<JpegDiscreteCosineTransformSelector> selectors,
        scoped Span<int> predictors,
        JpegDiscreteCosineTransformUnit unit,
        scoped ref int emptyBlocks)
    {
        foreach (var selector in selectors)
        {
            ref readonly var component = ref _components[selector.Component];
            var width = unit.Interleaved ? component.Sampling.Width : 1;
            var height = unit.Interleaved ? component.Sampling.Height : 1;
            var first = component.Offset + (unit.Column * width) + (unit.Row * height * component.Stride);
            for (var row = 0; row < height; row++)
            {
                var offset = first + (row * component.Stride);
                for (var column = 0; column < width; column++)
                {
                    var block = _coefficients.Slice((offset + column) * JpegDiscreteCosineTransformOrder.Coefficients, JpegDiscreteCosineTransformOrder.Coefficients);
                    ReadBlock(ref bits, selector, block, ref predictors[selector.Component], ref emptyBlocks);
                    if (bits.FailedAtEnd)
                    {
                        return;
                    }
                }
            }
        }
    }

    /// <summary>Applies the current scan operation to one coefficient block.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="selector">The selected entropy tables.</param>
    /// <param name="block">The block's coefficients.</param>
    /// <param name="predictor">The component's average prediction state.</param>
    /// <param name="emptyBlocks">The remaining blocks in a progressive end run.</param>
    private void ReadBlock(scoped ref JpegEntropyBits bits, JpegDiscreteCosineTransformSelector selector, scoped Span<int> block, scoped ref int predictor, scoped ref int emptyBlocks)
    {
        if (spectral.Start == 0)
        {
            JpegDiscreteCosineTransformCoefficients.ReadAverage(ref bits, _tables, selector.ConstantCoefficientTable, spectral, ref predictor, ref block[0]);
            if (spectral.End == 0 || bits.FailedAtEnd)
            {
                return;
            }
        }

        if (spectral.High == 0)
        {
            JpegDiscreteCosineTransformCoefficients.ReadDetail(ref bits, _tables, selector.RemainingCoefficientsTable, spectral, block, ref emptyBlocks, progressive);
        }
        else
        {
            JpegDiscreteCosineTransformCoefficients.RefineDetail(ref bits, _tables, selector.RemainingCoefficientsTable, spectral, block, ref emptyBlocks);
        }
    }
}
