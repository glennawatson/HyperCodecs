// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>The VP6 prediction loop filter of section 11.3, which smooths a block edge inside a prediction window.</summary>
internal static class Vp6LoopFilter
{
    /// <summary>The mask of the quantizer field.</summary>
    internal const int QuantizerMask = 0x3F;

    /// <summary>The window column or row just past the block's far edge.</summary>
    private const int FarEdge = 10;

    /// <summary>The weight of the samples next to the edge.</summary>
    private const int InnerWeight = 3;

    /// <summary>The rounding added before the filter's divide by eight.</summary>
    private const int Rounding = 4;

    /// <summary>The shift of the filter's divide by eight.</summary>
    private const int Shift = 3;

    /// <summary>The mask that keeps a whole-sample offset within a block.</summary>
    private const int BlockMask = 7;

    /// <summary>
    /// Bounds a filter change: changes smaller than the limit pass, and larger ones fall back to zero at twice the limit.
    /// This is the reference decoder's bounding table computed directly.
    /// </summary>
    /// <param name="change">The unbounded change.</param>
    /// <param name="limit">The limit for the quantizer.</param>
    /// <returns>The bounded change.</returns>
    internal static int Bound(int change, int limit)
    {
        var magnitude = Math.Abs(change);
        var bounded = magnitude < limit ? magnitude : Math.Max((limit << 1) - magnitude, 0);
        return change < 0 ? -bounded : bounded;
    }

    /// <summary>Filters the block edges that a whole-sample offset moves inside the 12 by 12 prediction window.</summary>
    /// <param name="window">The window, with the block's top-left sample at column 2, row 2.</param>
    /// <param name="limit">The limit for the quantizer.</param>
    /// <param name="offsetX">The whole-sample horizontal offset.</param>
    /// <param name="offsetY">The whole-sample vertical offset.</param>
    internal static void Filter(Span<byte> window, int limit, int offsetX, int offsetY)
    {
        var column = offsetX & BlockMask;
        if (column != 0)
        {
            FilterEdge(window, limit, FarEdge - column, Vp6Prediction.WindowSize, 1);
        }

        var row = offsetY & BlockMask;
        if (row != 0)
        {
            FilterEdge(window, limit, (FarEdge - row) * Vp6Prediction.WindowSize, 1, Vp6Prediction.WindowSize);
        }
    }

    /// <summary>Filters one edge across the whole window.</summary>
    /// <param name="window">The window.</param>
    /// <param name="limit">The limit for the quantizer.</param>
    /// <param name="start">The first sample after the edge.</param>
    /// <param name="along">The step along the edge.</param>
    /// <param name="across">The step across the edge.</param>
    private static void FilterEdge(Span<byte> window, int limit, int start, int along, int across)
    {
        var position = start;
        for (var index = 0; index < Vp6Prediction.WindowSize; index++, position += along)
        {
            var before = window[position - across];
            var after = window[position];
            var input = window[position - across - across] - window[position + across] + ((after - before) * InnerWeight);
            var change = Bound((input + Rounding) >> Shift, limit);
            window[position - across] = (byte)Math.Clamp(before + change, byte.MinValue, byte.MaxValue);
            window[position] = (byte)Math.Clamp(after - change, byte.MinValue, byte.MaxValue);
        }
    }
}
