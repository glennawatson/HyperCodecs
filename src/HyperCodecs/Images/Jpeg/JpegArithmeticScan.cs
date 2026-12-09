// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes a sequential SOF9 scan in minimum coded unit order.</summary>
/// <param name="coefficients">The padded component coefficient planes.</param>
/// <param name="components">The component geometry in frame order.</param>
/// <param name="conditioning">The current conditioning parameters.</param>
internal readonly ref struct JpegArithmeticScan(
    Span<int> coefficients,
    ReadOnlySpan<JpegComponent> components,
    ReadOnlySpan<JpegArithmeticCondition> conditioning)
{
    /// <summary>The maximum number of supported components.</summary>
    private const int ComponentLimit = 4;

    /// <summary>The mask for the repeating RST0 through RST7 marker indices.</summary>
    private const int RestartMask = 7;

    /// <summary>The padded coefficient planes.</summary>
    private readonly Span<int> _coefficients = coefficients;

    /// <summary>The frame component geometry.</summary>
    private readonly ReadOnlySpan<JpegComponent> _components = components;

    /// <summary>The active table conditioning bounds.</summary>
    private readonly ReadOnlySpan<JpegArithmeticCondition> _conditioning = conditioning;

    /// <summary>Reads all coded units in the scan and leaves its next marker unread.</summary>
    /// <param name="source">The bytes after the scan header.</param>
    /// <param name="selectors">The component and table selectors in scan order.</param>
    /// <param name="interleavedUnits">The interleaved minimum coded unit grid.</param>
    /// <param name="restartInterval">The number of coded units between restart markers, or zero.</param>
    /// <param name="cancellationToken">Cancels scan decoding.</param>
    /// <returns>The number of entropy bytes consumed before the next marker.</returns>
    internal int Read(
        ReadOnlySpan<byte> source,
        scoped ReadOnlySpan<JpegDiscreteCosineTransformSelector> selectors,
        ImageSize interleavedUnits,
        int restartInterval,
        CancellationToken cancellationToken)
    {
        Span<byte> differenceProbabilities = stackalloc byte[JpegArithmeticCondition.Destinations * JpegArithmeticCoefficients.AverageBins];
        Span<byte> coefficientProbabilities = stackalloc byte[JpegArithmeticCondition.Destinations * JpegArithmeticCoefficients.DetailBins];
        Span<int> predictors = stackalloc int[ComponentLimit];
        Span<int> contexts = stackalloc int[ComponentLimit];
        var state = new JpegArithmeticScanState(differenceProbabilities, coefficientProbabilities, predictors, contexts, _conditioning);
        state.Reset();
        var reader = new JpegArithmeticReader(source);
        var interleaved = selectors.Length > 1;
        var units = interleaved ? interleavedUnits : _components[selectors[0].Component].Size;
        var nextRestart = restartInterval;
        var restart = 0;
        var unit = 0;
        for (var row = 0; row < units.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < units.Width; column++)
            {
                if (unit != 0 && unit == nextRestart)
                {
                    reader.Restart(restart, cancellationToken);
                    state.Reset();
                    nextRestart += restartInterval;
                    restart = (restart + 1) & RestartMask;
                }

                ReadUnit(ref reader, state, selectors, new(column, row, interleaved));
                unit++;
            }
        }

        reader.Finish(cancellationToken);
        return reader.Consumed;
    }

    /// <summary>Decodes each component block in one minimum coded unit.</summary>
    /// <param name="reader">The arithmetic entropy stream.</param>
    /// <param name="state">The active tables and per-component average state.</param>
    /// <param name="selectors">The component and table selectors in scan order.</param>
    /// <param name="unit">The coded unit position and layout.</param>
    private void ReadUnit(
        scoped ref JpegArithmeticReader reader,
        scoped JpegArithmeticScanState state,
        scoped ReadOnlySpan<JpegDiscreteCosineTransformSelector> selectors,
        JpegDiscreteCosineTransformUnit unit)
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
                    JpegArithmeticScanState.ReadBlock(state, ref reader, selector, block);
                }
            }
        }
    }
}
