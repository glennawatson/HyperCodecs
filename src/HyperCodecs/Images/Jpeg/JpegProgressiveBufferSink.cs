// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Stores each quantised block in zigzag order so spectral bands are contiguous.</summary>
/// <param name="buffer">The output coefficient pages.</param>
internal ref struct JpegProgressiveBufferSink(JpegProgressiveBuffer buffer) : IJpegEncoderBlockSink
{
    /// <summary>The coefficient storage for the frame.</summary>
    private readonly JpegProgressiveBuffer _buffer = buffer;

    /// <summary>The slots still available on the current page.</summary>
    private Span<short> _remaining;

    /// <summary>The next page to use.</summary>
    private int _page;

    /// <inheritdoc/>
    void IJpegEncoderBlockSink.WriteBlock(scoped ReadOnlySpan<int> coefficients, int pair, scoped ref int predictor)
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        if (_remaining.IsEmpty)
        {
            _remaining = _buffer.Page(_page);
            _page++;
        }

        var order = JpegDiscreteCosineTransformOrder.Zigzag;
        var target = _remaining[..Block];
        for (var index = 0; index < target.Length; index++)
        {
            // Quantised coefficients from an eight-bit FDCT fit in a signed 16-bit sample.
            target[index] = (short)coefficients[order[index]];
        }

        _remaining = _remaining[Block..];
    }

    /// <inheritdoc/>
    readonly void IJpegRestartSink.Restart(int index)
    {
        // This pass visits coefficients, not coded intervals.
    }
}
